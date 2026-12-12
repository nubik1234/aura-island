using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace Aura;

internal sealed partial class Island
{
    private const string BridgeOrigin = "chrome-extension://debcnhaocdmlcnkjfiohamamfpbfaekk";
    private static readonly HttpClient CoverClient = new(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(6) };
    private HttpListener? browserBridge;
    private string browserTrack = "", browserArtist = "", browserArtworkUrl = "";
    private bool browserVideo, browserPlaying;
    private int browserTab = -1;
    private TimeSpan browserPosition, browserDuration;
    private BrowserCommand? browserCommand;
    private sealed record BrowserCommand(int Tab, string Action, double Seconds, double Fraction, DateTimeOffset Expires);

    private bool BrowserControlsAvailable => BrowserBridgeActive && browserTab >= 0;

    private bool QueueBrowserCommand(string action, double seconds = 0)
    {
        if (!BrowserControlsAvailable || browserVideo && action is ("shuffle" or "repeat")) return false;
        var fraction = browserDuration > TimeSpan.Zero ? Math.Clamp(seconds / browserDuration.TotalSeconds, 0, 1) : 0;
        browserCommand = new BrowserCommand(browserTab, action, seconds, fraction, DateTimeOffset.UtcNow.AddSeconds(5));
        return true;
    }
    private DateTimeOffset browserTrackExpires;
    private BitmapImage? browserArtwork;
    private bool BrowserBridgeActive => DateTimeOffset.UtcNow < browserTrackExpires && browserTrack.Length > 0 &&
        (!playing || mediaSourceLabel.Length != 0);

    private void StartBrowserBridge(int port = 43187)
    {
        var listener = new HttpListener();
        try
        {
            listener.Prefixes.Add($"http://127.0.0.1:{port}/aura/");
            listener.Start();
            browserBridge = listener;
            _ = ReadBrowserUpdates(listener);
        }
        catch (HttpListenerException) { listener.Close(); }
    }

    private async Task ReadBrowserUpdates(HttpListener listener)
    {
        while (listener.IsListening)
        {
            HttpListenerContext context;
            try { context = await listener.GetContextAsync().ConfigureAwait(false); }
            catch (Exception error) when (error is HttpListenerException or ObjectDisposedException) { return; }
            _ = ReceiveBrowserUpdate(context);
        }
    }

    private async Task ReceiveBrowserUpdate(HttpListenerContext context)
    {
        var request = context.Request;
        try
        {
            if (!request.IsLocal || request.Headers["Origin"] != BridgeOrigin)
            { context.Response.StatusCode = 403; return; }
            context.Response.Headers["Access-Control-Allow-Origin"] = BridgeOrigin;
            if (request.HttpMethod == "OPTIONS")
            {
                context.Response.Headers["Access-Control-Allow-Methods"] = "POST";
                context.Response.Headers["Access-Control-Allow-Headers"] = "content-type";
                context.Response.Headers["Access-Control-Allow-Private-Network"] = "true";
                context.Response.StatusCode = 204;
                return;
            }
            if (request.HttpMethod != "POST" || request.ContentLength64 is < 2 or > 120000)
            { context.Response.StatusCode = 400; return; }
            using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(3));
            using var payload = await JsonDocument.ParseAsync(request.InputStream, cancellationToken: timeout.Token)
                .ConfigureAwait(false);
            var root = payload.RootElement;
            string Field(string key, int max) => root.TryGetProperty(key, out var item) &&
                item.ValueKind == JsonValueKind.String && item.GetString() is { } value && value.Length <= max
                ? value.Trim() : "";
            var title = Field("title", 300);
            if (title.Length == 0) { context.Response.StatusCode = 400; return; }
            var artist = Field("artist", 200);
            var image = Field("image", 1500);
            var video = Field("type", 10) == "video";
            double Number(string key) => root.TryGetProperty(key, out var element) && element.ValueKind == JsonValueKind.Number &&
                element.TryGetDouble(out var value) && double.IsFinite(value) ? value : 0;
            var tab = root.TryGetProperty("tab", out var tabElement) && tabElement.ValueKind == JsonValueKind.Number &&
                tabElement.TryGetInt32(out var tabId) && tabId >= 0 ? tabId : -1;
            var isPlaying = !root.TryGetProperty("playing", out var state) || state.ValueKind == JsonValueKind.True;
            var duration = TimeSpan.FromSeconds(Math.Clamp(Number("duration"), 0, 86400));
            var position = TimeSpan.FromSeconds(Math.Clamp(Number("position"), 0, duration.TotalSeconds));
            var png = Field("png", 110000);
            var command = await Dispatcher.InvokeAsync(() =>
            {
                if (png.Length > 0)
                {
                    if (browserTab == tab && browserArtworkUrl == image && browserTrack == title)
                        SetPngBrowserArtwork(png);
                    return null;
                }
                _ = ApplyBrowserTrack(title, artist, image, video, tab, isPlaying, position, duration);
                if (browserCommand is not { } pending || pending.Tab != tab || pending.Expires < DateTimeOffset.UtcNow)
                    return null;
                browserCommand = null;
                return pending;
            });
            if (command is null) { context.Response.StatusCode = 204; return; }
            var message = JsonSerializer.SerializeToUtf8Bytes(new
                { action = command.Action, seconds = command.Seconds, fraction = command.Fraction });
            context.Response.ContentType = "application/json";
            context.Response.ContentLength64 = message.Length;
            await context.Response.OutputStream.WriteAsync(message, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception error) when (error is JsonException or IOException or InvalidOperationException or OperationCanceledException)
        { context.Response.StatusCode = 400; }
        finally { context.Response.Close(); }
    }

    private async Task ApplyBrowserTrack(string title, string artist, string image, bool video, int tab,
        bool isPlaying, TimeSpan position, TimeSpan duration)
    {
        if (closing || !isPlaying && tab != browserTab && browserPlaying &&
            DateTimeOffset.UtcNow < browserTrackExpires) return;
        browserTrack = title;
        browserArtist = artist;
        browserVideo = video;
        browserTab = tab;
        browserPlaying = isPlaying;
        browserPosition = position;
        webSample=Environment.TickCount64;
        browserDuration = duration;
        browserTrackExpires = DateTimeOffset.UtcNow.AddSeconds(6);
        var changed = browserArtworkUrl != image;
        if (changed) { browserArtwork = null; browserArtworkUrl = image; }
        Refresh();
        if (browserArtwork is not null || !changed || !Uri.TryCreate(image, UriKind.Absolute, out var url) || !AllowedBrowserArtwork(url)) return;
        try
        {
            using var response = await CoverClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength is > 3000000 ||
                response.Content.Headers.ContentType?.MediaType?.StartsWith("image/") != true) return;
            using var input = await response.Content.ReadAsStreamAsync();
            using var memory = new MemoryStream();
            using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(6));
            var buffer = new byte[65536];
            int count;
            while ((count = await input.ReadAsync(buffer, timeout.Token)) > 0)
            {
                if (memory.Length + count > 3000000) return;
                memory.Write(buffer, 0, count);
            }
            if (closing || browserArtworkUrl != image || browserArtwork is not null) return;
            memory.Position = 0;
            browserArtwork = DecodeBrowserArtwork(memory);
            Refresh();
        }
        catch (Exception error) when (error is IOException or HttpRequestException or
            OperationCanceledException or NotSupportedException or FormatException) { }
    }

    private void SetPngBrowserArtwork(string png)
    {
        try
        {
            using var source = new MemoryStream(Convert.FromBase64String(png));
            browserArtwork = DecodeBrowserArtwork(source);
            Refresh();
        }
        catch (Exception error) when (error is FormatException or IOException or NotSupportedException) { }
    }

    private static BitmapImage DecodeBrowserArtwork(Stream stream)
    {
        var result = new BitmapImage();
        result.BeginInit();
        result.CacheOption = BitmapCacheOption.OnLoad;
        result.DecodePixelWidth = 160;
        result.StreamSource = stream;
        result.EndInit();
        return result;
    }

    private static bool AllowedBrowserArtwork(Uri url) => url.Scheme == Uri.UriSchemeHttps && url.IsDefaultPort &&
        url.UserInfo.Length == 0 && (url.IdnHost is "i.ytimg.com" or "avatars.yandex.net" or "avatars.mds.yandex.net" ||
            url.IdnHost.EndsWith(".yandex.net", StringComparison.Ordinal) &&
            url.IdnHost.StartsWith("avatars", StringComparison.Ordinal));
}
