using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Aura;

internal sealed partial class Island
{
    private static readonly (string Name, string Url)[] SpokenSites =
    {
        ("ютуб", "https://www.youtube.com/"), ("youtube", "https://www.youtube.com/"),
        ("яндекс", "https://ya.ru/"), ("яндекс музыка", "https://music.yandex.ru/"),
        ("chatgpt", "https://chatgpt.com/"),
        ("гугл", "https://www.google.com/"), ("google", "https://www.google.com/")
    };

    private static bool TryVoiceReminder(string command, out string text, out TimeSpan delay)
    {
        var request = command["напомни ".Length..].Trim();
        text = "";
        delay = default;
        if (request.StartsWith("через ", StringComparison.Ordinal))
        {
            if (!Voice.TryReadDelay(request["через ".Length..], out delay, out text)) return false;
        }
        else
        {
            var split = request.LastIndexOf(" через ", StringComparison.Ordinal);
            if (split < 1 || !Voice.TryReadDelay(request[(split + " через ".Length)..], out delay, out var rest) ||
                rest.Length > 0) return false;
            text = request[..split].Trim();
        }
        if (text.StartsWith("мне ", StringComparison.Ordinal)) text = text[4..];
        return text.Length > 0;
    }

    private async Task<string> OpenSpokenTarget(string name, string spoken)
    {
        var original = Regex.Match(spoken, @"(?:^|\s)(?:открой|открою|откроем|откроет|открыть|запусти|запустить|запустим|запустишь|open|launch|перейди\s+на|go\s+to)\s+(?<target>.+)$",
            RegexOptions.IgnoreCase).Groups["target"].Value.Trim();
        if (original.Length == 0) original = name;
        original = Regex.Replace(original, @"[, ]+пожалуйста[.?!]*$", "", RegexOptions.IgnoreCase);
        var explicitApp = IsAppRequest(name);
        var explicitGame = name.StartsWith("игру ", StringComparison.Ordinal);
        var explicitFile = Regex.IsMatch(name, @"^(?:файл|папку|документ)\s+");
        var explicitSite = Regex.IsMatch(name, @"^(?:сайт|вкладку)\s+");
        original = Regex.Replace(original, @"^(?:файл|папку|документ|игру|сайт|вкладку|программу|приложени[ея])\s+", "",
            RegexOptions.IgnoreCase).Trim().Trim('"', '«', '»');
        var target = Voice.Normalize(original);
        if (!explicitFile && !explicitSite && target is ("с тим" or "стим" or "стимм" or "s team" or "ste am"))
        {
            target = "steam";
            original = "Steam";
        }
        if (!explicitFile && !explicitSite) target = DesktopAppAlias(target);
        if (target is "музыка яндекс" or "yandex music" or "яндекс мьюзик") target = "яндекс музыка";
        try
        {
            var musicApp = SimilarNameScore(target, "Яндекс Музыка") >= 80;
            if (musicApp && !explicitFile && !explicitSite && !verify)
            {
                if (!HasNewMusicClient())
                {
                    if (explicitApp) return "Новый клиент Яндекс Музыки не найден.";
                    Desktop.Open("https://music.yandex.ru/");
                    return "Открываю Яндекс Музыку в браузере.";
                }
                OpenNewMusic();
                return "Открываю новую Яндекс Музыку.";
            }
            if (!explicitApp && !explicitFile && !(musicApp && !explicitSite) && TryRecognizeSite(original, target, out var url))
            {
                if (!verify) Desktop.Open(url);
                return $"Открываю {new Uri(url).Host}";
            }
            if (IsLocalPath(original) && (File.Exists(original) || Directory.Exists(original)))
            {
                if (!verify) Desktop.Open(original);
                return $"Открываю {Path.GetFileName(Path.TrimEndingDirectorySeparator(original))}";
            }
            var folders = KnownVoiceFolders();
            var known = folders.FirstOrDefault(folder => folder.Aliases.Contains(target, StringComparer.Ordinal));
            if (known.Path is not null && Directory.Exists(known.Path))
            {
                if (!verify) Desktop.Open(known.Path);
                return $"Открываю папку «{known.Aliases[0]}»";
            }

            if (!explicitFile && !explicitSite)
            {
                if (explicitGame || !explicitApp)
                {
                    var games = await Task.Run(() => ReadSteamGames().Select(game => (Game: game,
                        Score: SimilarNameScore(target, game.Name))).Where(game => game.Score >= 80)
                        .OrderByDescending(game => game.Score).Take(3).ToArray());
                    if (games.Length > 0 && (explicitGame || games[0].Score == 100))
                    {
                        if (games.Length > 1 && games[0].Score - games[1].Score < 5)
                            return "Нашёл несколько игр: " + string.Join(", ", games.Select(item => item.Game.Name)) + ".";
                        if (!verify) Desktop.Open("steam://rungameid/" + games[0].Game.Id);
                        return $"Запускаю игру «{games[0].Game.Name}» через Steam.";
                    }
                }
                var match = await FindInstalledApp(target);
                if (match.App is { } app)
                {
                    if (!verify)
                    {
                        if (IsLocalPath(app.AppId)) Desktop.Open(app.AppId);
                        else
                        {
                            var launcher = new System.Diagnostics.ProcessStartInfo("explorer.exe") { UseShellExecute = false };
                            launcher.ArgumentList.Add(@"shell:AppsFolder\" + app.AppId);
                            System.Diagnostics.Process.Start(launcher)?.Dispose();
                        }
                    }
                    return "Открываю «" + app.Name + "»";
                }
                if (match.Options.Length > 0)
                    return "Нашёл похожие приложения: " + string.Join(", ", match.Options) + ". Назови полное имя.";
            }
            if (!explicitFile && (!explicitApp || target == "chatgpt") && TryRecognizeSite(original, target, out var site))
            {
                if (!verify) Desktop.Open(site);
                return $"Открываю {new Uri(site).Host}";
            }
            if (explicitSite && target.Length > 0)
            {
                if (!verify) Desktop.Open("https://ya.ru/search/?text=" + Uri.EscapeDataString(original));
                return $"Ищу сайт «{original}» в Яндексе";
            }
            if (explicitFile)
                return await SearchSpokenFile(target, name.StartsWith("папку ", StringComparison.Ordinal), true);
            var candidates = await Task.Run(() => FindVoiceTargets(target, folders.Select(folder => folder.Path)
                .Concat(new[] { Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms) })).Take(3).ToArray());
            if (candidates.Length == 1)
            {
                if (!verify) Desktop.Open(candidates[0]);
                return $"Открываю {Path.GetFileName(candidates[0])}";
            }
            if (candidates.Length > 1)
                return "Нашёл несколько совпадений. Назови имя с расширением или добавь нужный файл как ярлык.";
            return "Не нашёл такой файл, папку или сайт. Назови точный путь, адрес или добавь ярлык в разделе «Запуск».";
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or IOException or
            UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return "Не удалось открыть этот адрес или файл.";
        }
    }

    private static bool IsAppRequest(string target) =>
        Regex.IsMatch(target, @"^(?:приложени[ея]|программу|игру)\s+");

    private static bool IsLocalPath(string target) =>
        target.Length >= 3 && char.IsAsciiLetter(target[0]) && target[1] == ':' && target[2] is '\\' or '/';

    private static bool TryRecognizeSite(string original, string normalized, out string url)
    {
        if (normalized is "подписки" or "подпитски")
        {
            url = "https://www.youtube.com/feed/subscriptions";
            return true;
        }
        if (Regex.IsMatch(normalized, @"\b(?:ютуб\p{L}*|ютюб\p{L}*|youtube)\b"))
        {
            if (Regex.IsMatch(normalized, @"понравивш|лайк|избранн"))
            { url = "https://www.youtube.com/playlist?list=LL"; return true; }
            if (normalized.Contains("подписк", StringComparison.Ordinal))
            { url = "https://www.youtube.com/feed/subscriptions"; return true; }
        }
        var siteName = DesktopAppAlias(normalized) == "chatgpt" ? "chatgpt" : normalized;
        var known = SpokenSites.FirstOrDefault(site => site.Name == siteName);
        if (known.Url is not null) { url = known.Url; return true; }
        if (TrySiteUri(original, out var fromAddress)) { url = fromAddress.AbsoluteUri; return true; }
        if (IsLocalPath(original)) { url = ""; return false; }
        var spokenAddress = Regex.Replace(original, @"\s+точка\s+", ".", RegexOptions.IgnoreCase);
        if (Regex.IsMatch(spokenAddress,
            @"^(?:www\.)?[\p{L}\d](?:[\p{L}\d-]*[\p{L}\d])?(?:\.[\p{L}\d](?:[\p{L}\d-]*[\p{L}\d])?)*\.(?:ru|рф|com|net|org|io|su|me|tv|dev|gg)(?:/[^\s]*)?$",
            RegexOptions.IgnoreCase) && TrySiteUri("https://" + spokenAddress, out var siteAddress))
        {
            url = siteAddress.AbsoluteUri;
            return true;
        }
        url = "";
        return false;
    }

    private static (string[] Aliases, string Path)[] KnownVoiceFolders()
    {
        var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return new[]
        {
            (new[] { "рабочий стол" }, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
            (new[] { "документы", "мои документы" }, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
            (new[] { "загрузки", "загрузок" }, Path.Combine(user, "Downloads")),
            (new[] { "изображения", "картинки" }, Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)),
            (new[] { "видео", "мои видео" }, Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)),
            (new[] { "музыка", "музыку" }, Environment.GetFolderPath(Environment.SpecialFolder.MyMusic))
        };
    }

    private static IEnumerable<string> FindVoiceTargets(string name, IEnumerable<string> folders)
    {
        if (name.Length == 0) yield break;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden
        };
        foreach (var folder in folders.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var inspected = 0;
            foreach (var path in Directory.EnumerateFileSystemEntries(folder, "*", options))
            {
                if (++inspected > 20000) break;
                var file = Path.GetFileName(path);
                if ((Voice.Normalize(file) == name || Voice.Normalize(Path.GetFileNameWithoutExtension(file)) == name) &&
                    seen.Add(path)) yield return path;
            }
        }
    }
}







