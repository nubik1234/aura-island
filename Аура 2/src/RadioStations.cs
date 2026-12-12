using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Aura;

internal sealed partial class Island
{
    private async Task ShowRadioStations()
    {
        var list = new StackPanel { Margin = new Thickness(14) };
        var status = new TextBlock { Text = "Загружаю каталог Radio Browser…", TextWrapping = TextWrapping.Wrap };
        status.SetResourceReference(TextBlock.ForegroundProperty, "ThemeInk");
        list.Children.Add(status);
        var dialog = ShowToolPanel("Интернет-радио", new ScrollViewer { MaxHeight = 440, Content = list });
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                "https://de1.api.radio-browser.info/json/stations/topvote/35?hidebroken=true");
            request.Headers.UserAgent.ParseAdd("AuraIsland/1.4 (https://github.com/nubik1234/aura-island)");
            using var response = await LyricsClient.SendAsync(request, speechLifetime.Token);
            response.EnsureSuccessStatusCode();
            using var data = JsonDocument.Parse(await response.Content.ReadAsStringAsync(speechLifetime.Token));
            if (!dialog.IsVisible) return;
            var count = 0;
            foreach (var station in data.RootElement.EnumerateArray())
            {
                if (!station.TryGetProperty("url_resolved", out var url) || url.ValueKind != JsonValueKind.String ||
                    !Uri.TryCreate(url.GetString(), UriKind.Absolute, out var address) || address.Scheme != "https" ||
                    address.UserInfo.Length > 0 || !station.TryGetProperty("name", out var name) ||
                    name.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(name.GetString())) continue;
                var button = new Button { Content = name.GetString()!.Trim(), ToolTip = address.Host };
                button.Click += (_, _) =>
                {
                    try { Desktop.Open(address.AbsoluteUri); }
                    catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
                    { status.Text = "Не удалось открыть станцию."; }
                };
                list.Children.Add(button);
                if (++count == 10) break;
            }
            status.Text = count > 0 ? "Станция откроется в браузере." : "Каталог не вернул доступных HTTPS-станций.";
        }
        catch (Exception error) when (error is HttpRequestException or JsonException or OperationCanceledException or InvalidOperationException)
        { if (dialog.IsVisible) status.Text = "Не удалось загрузить каталог станций."; }
    }
}
