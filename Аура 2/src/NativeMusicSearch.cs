using System;
using System.Linq;
using System.Threading.Tasks;

namespace Aura;

internal sealed partial class Island
{
    private async Task<string?> PlayNativeMusicSearch(string title)
    {
        OpenMusicSearch(title, "playlists");
        for (var attempt = 0; attempt < 10 && !closing; attempt++)
        {
            var found = await Task.Run(() => VisitNativeMusic(document =>
                IsMusicSearch(document, title) && Descendants(document).Any(link =>
                    link.Role == LinkRole && link.Value?.StartsWith("music-application://desktop/playlists?", StringComparison.Ordinal) == true &&
                    (MusicTitleMatches(link.Name, title) || MusicTitleMatches(link.Name, "плейлист " + title)) &&
                    link.Activate())));
            if (found)
            {
                await Task.Delay(450);
                var playlist = await PlayNativePlaylist(title);
                if (playlist is not null) return playlist;
                break;
            }
            await Task.Delay(300);
        }
        if (closing) return null;
        OpenNewMusic("yandexmusic:///");
        for (var attempt = 0; attempt < 10 && !closing; attempt++)
        {
            var wave = await Task.Run(() => VisitNativeMusic(document =>
            {
                if (document.Value != "music-application://desktop/") return false;
                return Descendants(document)
                    .Where(item => MatchesThemedWave(item.Name, title))
                    .SelectMany(item => Descendants(item))
                    .Any(item => item.Role == ButtonRole && (item.Name == "пауза" ||
                        item.Name == "воспроизведение" && item.Activate()));
            }));
            if (wave) return $"Включаю тематическую «Мою волну» по запросу «{title}».";
            await Task.Delay(300);
        }
        if (closing) return null;

        OpenMusicSearch(title, "tracks");
        for (var attempt = 0; attempt < 14 && !closing; attempt++)
        {
            var track = await Task.Run(() => VisitNativeMusic(document =>
            {
                if (!IsMusicSearch(document, title)) return false;
                return Descendants(document).Any(item =>
                {
                    if (item.Role != ButtonRole || item.Name != "воспроизведение" || item.Parent is not { } row)
                        return false;
                    return Descendants(row).Any(link => link.Role == LinkRole &&
                        link.Value?.StartsWith("music-application://desktop/album/track", StringComparison.Ordinal) == true)
                        && item.Activate();
                });
            }));
            if (track) return $"Включаю трек из результатов поиска «{title}».";
            await Task.Delay(300);
        }
        return null;
    }

    private static void OpenMusicSearch(string title, string type) =>
        OpenNewMusic("yandexmusic://search?text=" + Uri.EscapeDataString(title) + "&type=" + type);

    private static bool IsMusicSearch(MusicAccessible document, string title) =>
        Uri.TryCreate(document.Value, UriKind.Absolute, out var address) &&
        address.Scheme == "music-application" && address.Host == "desktop" && address.AbsolutePath == "/search" &&
        address.Query.TrimStart('?').Split('&').Any(parameter =>
            parameter.StartsWith("text=", StringComparison.Ordinal) &&
            Voice.Normalize(Uri.UnescapeDataString(parameter[5..].Replace('+', ' '))) == Voice.Normalize(title));

    private static bool MatchesThemedWave(string name, string title)
    {
        foreach (var prefix in new[] { "моя волна по жанру ", "моя волна ", "моя волна треки исполнителя " })
        {
            if (!name.StartsWith(prefix, StringComparison.Ordinal)) continue;
            var theme = name[prefix.Length..];
            if (MusicTitleMatches(theme, title) ||
                theme.Replace(" ", "") == Voice.Normalize(title).Replace(" ", "")) return true;
        }
        return false;
    }
}
