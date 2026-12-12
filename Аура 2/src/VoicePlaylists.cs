using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Aura;

internal sealed partial class Island
{
    private static string NormalizeActionPhrase(string command)
    {
        command = Regex.Replace(command, @"^(?:(?:пожалуйста|давай|ну)\s+)+|\s+пожалуйста$", "");
        command = Regex.Replace(command, @"^(?:можешь|мог бы|не мог бы)\s+", "");
        command = Regex.Replace(command, @"^(?:закрыть|закроем|закроешь|закроют|закроет)\s+", "закрой ");
        command = Regex.Replace(command, @"^(?:запустить|запустим|запустишь)\s+", "запусти ");
        command = Regex.Replace(command, @"^(?:открою|откроем|откроет|открыть)\s+", "открой ");
        if (command is "выполни программу подписки" or "покажи подписки" or "подписки на ютубе" or "подписки" or "выполни программу подпитски")
            return "открой подписки";
        command = Regex.Replace(command, @"^выполни\s+(?=программу\s+)", "запусти ");
        return Regex.Replace(command, @"^(?:включил|включила|включит|включить|включу)\s+", "включи ");
    }

    private bool TryPlaylistCommand(string command, long current)
    {
        var compound = Regex.Match(command,
            @"^(?:открой|откроет|открыть|запусти)\s+яндекс\s+музык[ау]\s+и\s+(?:включи|включить|включит|запусти)\s+(.+)$");
        if (compound.Success) command = "включи " + compound.Groups[1].Value + " в яндекс музыке";
        if (Regex.IsMatch(command, @"^включи понравившиеся\s+трет(?:ья|ий|ь|ие)$"))
            command = "включи понравившиеся треки";
        if (!command.StartsWith("включи ", StringComparison.Ordinal) &&
            !command.StartsWith("запусти ", StringComparison.Ordinal)) return false;
        var body = command[(command.IndexOf(' ') + 1)..].Trim();
        var yandex = Regex.IsMatch(body, @"\b(?:в яндекс(?:е)? музык(?:е|а|у)|на яндекс(?:е)? музык(?:е|а|у)|(?:on|in) yandex music)\b",
            RegexOptions.IgnoreCase);
        var target = Regex.Replace(body, @"\s+(?:в яндекс(?:е)? музык(?:е|а|у)|на яндекс(?:е)? музык(?:е|а|у)|(?:on|in) yandex music)$", "",
            RegexOptions.IgnoreCase);
        var playlist = Regex.IsMatch(target, @"(?:^плейлист(?:\s|$)|\sплейлист$)");
        if (target.StartsWith("плейлист ", StringComparison.Ordinal))
            target = target["плейлист ".Length..];
        if (target.Length == 0 || target == "плейлист")
        {
            SetAssistantStage(AssistantStage.Error, "Назови плейлист, который хочешь включить.");
            return true;
        }
        var liked = Regex.IsMatch(target, @"^понравившиеся(?:\s+(?:треки|песни))?$") ||
            target is "мне нравится" or "любимые треки" or "лайкнутые треки" or "liked songs" or "my liked songs";
        var alias = ResolveShortcut(target);
        if (!command.StartsWith("включи ", StringComparison.Ordinal) && !yandex && !playlist && !liked && alias?.PlayOnSite != true && target is not ("моя волна" or "мою волну" or "my wave" or "liked songs" or "my liked songs" or "понравившиеся"))
            return false;
        ShowCommandResult(PlayRequestedPlaylist(target, alias, liked), current);
        return true;
    }

    private async Task<string> PlayRequestedPlaylist(string target, Shortcut? alias, bool liked)
    {
        var browser = alias?.Browser ?? BrowserChoice.Yandex;
        var destination = BuildPlaylistAddress(target, alias);
        try
        {
            if (verify) return "Маршрут: " + destination.AbsoluteUri;
            var wave = IsWaveRequest(target);
            if (HasNewMusicClient())
            {
                var native = wave ? await PlayNativeWave() : await PlayNativePlaylist(liked ? "Мне нравится" : target);
                if (native is not null) return native;
                if (!wave && !liked && !closing)
                {
                    var fallback = await PlayNativeMusicSearch(target);
                    if (fallback is not null) return fallback;
                }
            }
            OpenShortcut(new Shortcut(target, destination.AbsoluteUri, "Сайты", browser));
            return $"Передал браузеру запрос на воспроизведение «{target}». Проверь, что расширение «Аура Музыка» включено.";
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return error.Message;
        }
    }

    private static bool IsWaveRequest(string target) => target is "моя волна" or "мою волну" or "my wave";

    private static Uri BuildPlaylistAddress(string target, Shortcut? alias)
    {
        if (alias is not null && TrySiteUri(alias.Path, out var saved) && IsYandexMusic(saved))
            return WithBrowserAction(saved, "play");

        if (target.Contains("понравивш", StringComparison.Ordinal) || target is "мне нравится" or "любимые треки"
            or "лайкнутые треки" or "liked songs" or "my liked songs" or "favorites")
            return WithBrowserAction(new Uri("https://music.yandex.ru/collection"), "liked");
        if (IsWaveRequest(target))
            return WithBrowserAction(new Uri("https://music.yandex.ru/"), "play");
        var lookup = new Uri("https://music.yandex.ru/search?text=" + Uri.EscapeDataString(target) + "&type=playlists");
        return WithBrowserAction(lookup, "playlist", target);
    }

    private static Uri WithBrowserAction(Uri address, string action, string title = "")
    {
        var builder = new UriBuilder(address)
        {
            Query = (address.Query.Length > 0 ? address.Query[1..] + "&" : "") +
                "aura_action=" + Uri.EscapeDataString(action) +
                "&aura_at=" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture) +
                (title.Length > 0 ? "&aura_playlist=" + Uri.EscapeDataString(title) : "")
        };
        return builder.Uri;
    }
}


