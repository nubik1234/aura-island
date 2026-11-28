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
    private bool browserVideo;
    private DateTimeOffset browserTrackExpires;
    private BitmapImage? browserArtwork;
    private bool BrowserBridgeActive => DateTimeOffset.UtcNow < browserTrackExpires && browserTrack.Length > 0 &&
        (!playing || mediaSourceLabel.Length != 0);

    private void StartBrowserBridge()
    {
        var listener = new HttpListener();
        try
        {
            listener.Prefixes.Add("http://127.0.0.1:43187/aura/");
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
            if (request.HttpMethod != "POST" || request.ContentLength64 is < 2 or > 4096)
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
            context.Response.StatusCode = 204;
            _ = Dispatcher.InvokeAsync(() => ApplyBrowserTrack(title, artist, image, video));
        }
        catch (Exception error) when (error is JsonException or IOException or InvalidOperationException or OperationCanceledException)
        { context.Response.StatusCode = 400; }
        finally { context.Response.Close(); }
    }

    private async Task ApplyBrowserTrack(string title, string artist, string image, bool video)
    {
        if (closing) return;
        browserTrack = title;
        browserArtist = artist;
        browserVideo = video;
        browserTrackExpires = DateTimeOffset.UtcNow.AddSeconds(6);
        var changed = browserArtworkUrl != image;
        if (changed) { browserArtwork = null; browserArtworkUrl = image; }
        Refresh();
        if (!changed || !Uri.TryCreate(image, UriKind.Absolute, out var url) || !AllowedBrowserArtwork(url)) return;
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
            if (closing || browserArtworkUrl != image) return;
            memory.Position = 0;
            var coverImage = new BitmapImage();
            coverImage.BeginInit();
            coverImage.CacheOption = BitmapCacheOption.OnLoad;
            coverImage.DecodePixelWidth = 160;
            coverImage.StreamSource = memory;
            coverImage.EndInit();
            browserArtwork = coverImage;
            Refresh();
        }
        catch (Exception error) when (error is IOException or HttpRequestException or
            OperationCanceledException or NotSupportedException or FormatException) { }
    }

    private static bool AllowedBrowserArtwork(Uri url) => url.Scheme == Uri.UriSchemeHttps && url.IsDefaultPort &&
        url.UserInfo.Length == 0 && (url.IdnHost is "i.ytimg.com" or "avatars.yandex.net" or "avatars.mds.yandex.net" ||
            url.IdnHost.EndsWith(".yandex.net", StringComparison.Ordinal) &&
            url.IdnHost.StartsWith("avatars", StringComparison.Ordinal));
}
