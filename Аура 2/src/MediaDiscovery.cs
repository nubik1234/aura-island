using System;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Aura;

internal sealed partial class Island
{
    private static readonly HttpClient LyricsClient = new() { Timeout = TimeSpan.FromSeconds(8) };

    private void ShowMusicSearch()
    {
        var panel = new StackPanel { Margin = new Thickness(15) };
        var input = new TextBox { MaxLength = 180, ToolTip = "Песня, альбом или исполнитель" };
        panel.Children.Add(input);
        var buttons = new WrapPanel();
        panel.Children.Add(buttons);
        foreach (var (name, address) in new[]
        {
            ("Яндекс Музыка", "https://music.yandex.ru/search?text="),
            ("YouTube Music", "https://music.youtube.com/search?q="),
            ("Spotify", "https://open.spotify.com/search/"),
            ("VK Музыка", "https://vk.com/audio?q=")
        })
        {
            var button = new Button { Content = name };
            button.Click += (_, _) =>
            {
                if (string.IsNullOrWhiteSpace(input.Text)) { input.Focus(); return; }
                try { Desktop.Open(address + Uri.EscapeDataString(input.Text.Trim())); }
                catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
                { Announce("Не удалось открыть браузер."); }
            };
            buttons.Children.Add(button);
        }
        ShowToolPanel("Поиск музыки", panel);
        input.Focus();
    }

}
