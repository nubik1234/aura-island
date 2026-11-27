using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Aura;

internal sealed partial class Island
{
    private string[] recentFileResults = Array.Empty<string>();
    private DateTimeOffset fileResultsExpire;

    private bool TryFileVoiceCommand(string command, long interaction)
    {
        var choice = Regex.Match(command, @"^открой вариант (\d|один|первый|два|второй|три|третий)$");
        if (choice.Success)
        {
            var raw = choice.Groups[1].Value;
            var index = raw switch
            {
                "один" or "первый" => 1,
                "два" or "второй" => 2,
                "три" or "третий" => 3,
                _ => int.Parse(raw)
            };
            var selected = DateTimeOffset.Now < fileResultsExpire && index > 0 && index <= recentFileResults.Length
                ? recentFileResults[index - 1] : null;
            if (selected is null) Announce("Сначала попроси найти нужный файл.");
            else
            {
                try
                {
                    if (!verify) Desktop.Open(selected);
                    Announce($"Открываю «{Path.GetFileName(selected)}».");
                }
                catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
                { Announce("Не удалось открыть выбранный файл."); }
            }
            return true;
        }
        var search = Regex.Match(command, @"^(найди|поищи|покажи|найди и открой)\s+(файл|папку|документ)\s+(.+)$");
        if (!search.Success) return false;
        ShowCommandResult(SearchSpokenFile(search.Groups[3].Value, search.Groups[2].Value == "папку",
            search.Groups[1].Value == "найди и открой"), interaction);
        return true;
    }

    private async Task<string> SearchSpokenFile(string title, bool folders, bool open)
    {
        var type = folders ? "папку" : "файл";
        var candidates = await Task.Run(() => FindAcrossDisks(title, folders));
        recentFileResults = candidates;
        fileResultsExpire = DateTimeOffset.Now.AddMinutes(2);
        if (candidates.Length == 0)
            return $"Не нашёл {type} «{title}» в доступных папках за время поиска. Укажи диск, папку или полное имя.";
        if (open && candidates.Length == 1 && IsExactFileName(candidates[0], Voice.Normalize(title), folders))
        {
            if (!verify) Desktop.Open(candidates[0]);
            return $"Открываю «{Path.GetFileName(candidates[0])}».";
        }
        return "Нашёл варианты:\n" + string.Join("\n", candidates.Select((path, index) => $"{index + 1}. {path}")) +
            "\nСкажи «открой вариант один» или назови другой номер.";
    }

    private static bool IsExactFileName(string path, string name, bool folders)
    {
        var file = Path.GetFileName(path);
        return Voice.Normalize(file) == name ||
            !folders && Voice.Normalize(Path.GetFileNameWithoutExtension(file)) == name;
    }

    private static string[] FindAcrossDisks(string target, bool folders, string? fixtureRoot = null)
    {
        var name = Voice.Normalize(target);
        if (name.Length < 2) return Array.Empty<string>();
        var exact = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var partial = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var clock = Stopwatch.StartNew();
        void Scan(IEnumerable<string> roots, TimeSpan budget)
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 20,
                AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden
            };
            foreach (var root in roots.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (clock.Elapsed >= budget || exact.Count >= 3) return;
                try
                {
                    var entries = folders ? Directory.EnumerateDirectories(root, "*", options)
                        : Directory.EnumerateFiles(root, "*", options);
                    foreach (var path in entries)
                    {
                        if (clock.Elapsed >= budget || exact.Count >= 3) return;
                        var fileName = Path.GetFileName(path);
                        var full = Voice.Normalize(fileName);
                        var stem = folders ? full : Voice.Normalize(Path.GetFileNameWithoutExtension(fileName));
                        if (full == name || stem == name) exact.Add(path);
                        else if (partial.Count < 3 && name.Length >= 4 &&
                            (" " + stem + " ").Contains(" " + name + " ", StringComparison.Ordinal)) partial.Add(path);
                    }
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
        }
        Scan(fixtureRoot is null ? KnownVoiceFolders().Select(folder => folder.Path) : new[] { fixtureRoot },
            TimeSpan.FromSeconds(2));
        if (exact.Count == 0 && fixtureRoot is null)
        {
            var drives = DriveInfo.GetDrives().Where(drive => drive.DriveType is DriveType.Fixed or DriveType.Removable)
                .OrderBy(drive => drive.Name.StartsWith(Environment.SystemDirectory[..1], StringComparison.OrdinalIgnoreCase));
            foreach (var drive in drives)
            {
                if (clock.Elapsed.TotalSeconds >= 9 || exact.Count >= 3) break;
                Scan(new[] { drive.RootDirectory.FullName }, TimeSpan.FromSeconds(Math.Min(9, clock.Elapsed.TotalSeconds + 2)));
            }
        }
        return (exact.Count > 0 ? exact : partial).Take(3).ToArray();
    }
}
