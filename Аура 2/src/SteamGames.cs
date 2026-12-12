using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Aura;

internal sealed partial class Island
{
    private static string DesktopAppAlias(string name) => name switch
    {
        "с тим" or "стим" or "стимм" or "s team" or "ste am" => "steam",
        "дискорд" or "дискор" or "дискорт" or "дис корт" or "дис корд" or "дск орд" or "дскорд"
            or "дисковод" or "диск" or "скотт" or "дискриминант" or "дискомфорт" => "discord",
        "chat gpt" or "чат gpt" or "чат гпт" or "чат джипити" or "чад джипити" or "чат джи пи ти"
            or "чат джи пи тей" or "чад же пяти" or "чат же пяти" or "чад джи пи ти" or "чат г п т" => "chatgpt",
        "майнкрафт" or "майн крафт" or "майн" => "minecraft",
        "контр страйк" or "контр страйк 2" or "каунтер страйк" or "каунтер страйк 2" or "кс 2" or "кс2" or "cs2" => "counter strike 2",
        "дота" or "дота два" or "дота 2" => "dota 2",
        "валорант" or "валарант" => "valorant",
        "фортнайт" or "форт найт" => "fortnite",
        "рокет лига" or "рокет лиг" => "rocket league",
        "телеграм" or "телеграмм" => "telegram",
        "хром" or "гугл хром" => "google chrome",
        "блокнот" => "notepad",
        _ => name
    };

    private sealed record SteamGame(string Id, string Name);

    private static SteamGame? ParseSteamManifest(string content)
    {
        string? Field(string key) => Regex.Match(content,
            "\"" + key + "\"\\s+\"([^\"\\r\\n]*)\"", RegexOptions.IgnoreCase).Groups[1].Value;
        var id = Field("appid");
        var name = Field("name");
        if (id is null || !Regex.IsMatch(id, @"^[0-9]{1,12}$") || string.IsNullOrWhiteSpace(name)) return null;
        return new SteamGame(id, name);
    }

    private static HashSet<string> FindSteamLibraries()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (key?.GetValue("SteamPath") is string location && Directory.Exists(location))
            roots.Add(location);
        var standard = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
        if (Directory.Exists(standard)) roots.Add(standard);
        foreach (var root in roots.ToArray())
        {
            var libraries = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(libraries)) continue;
            try
            {
                foreach (Match match in Regex.Matches(File.ReadAllText(libraries), "\"path\"\\s+\"([^\"]+)\""))
                {
                    var path = match.Groups[1].Value.Replace(@"\\", @"\");
                    if (Directory.Exists(path)) roots.Add(path);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        return roots;
    }

    private static SteamGame[] ReadSteamGames()
    {
        var roots = FindSteamLibraries();
        var games = new Dictionary<string, SteamGame>();
        foreach (var root in roots)
        {
            var steamApps = Path.Combine(root, "steamapps");
            try
            {
                if (!Directory.Exists(steamApps)) continue;
                foreach (var manifest in Directory.EnumerateFiles(steamApps, "appmanifest_*.acf"))
                    if (ParseSteamManifest(File.ReadAllText(manifest)) is { } game) games[game.Id] = game;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        return games.Values.ToArray();
    }
}
