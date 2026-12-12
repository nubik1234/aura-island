using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Aura;

internal sealed partial class Island
{
    private sealed record SteamTransfer(string Id, string Name, long Received, long Total);
    private SteamTransfer? steamTransfer, readySteamGame;
    private double steamBytesPerSecond;
    private DateTimeOffset previousSteamSample, nextSteamSample;
    private bool checkingSteamDownloads;
    private TextBlock? steamProgressLabel;
    private Button? steamPlayButton;

    private static SteamTransfer? ReadSteamTransfer(string manifest)
    {
        var game = ParseSteamManifest(manifest);
        if (game is null) return null;
        long Count(string key)
        {
            var match = Regex.Match(manifest, "\"" + key + "\"\\s+\"(\\d+)\"");
            return long.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0;
        }
        var flags = Count("StateFlags");
        var total = Count("BytesToDownload");
        var received = Count("BytesDownloaded");
        if (total <= 0 || received > total || (flags & (1024 | 2048 | 1048576)) == 0) return null;
        return new SteamTransfer(game.Id, game.Name, received, total);
    }

    private static (bool SteamRunning, SteamTransfer? Active, bool PreviousComplete) SteamDownloads(string? previous)
    {
        var processes = Process.GetProcessesByName("steam");
        foreach (var process in processes) process.Dispose();
        if (processes.Length == 0) return (false, null, false);
        var transfers = new List<SteamTransfer>();
        var complete = false;
        foreach (var root in FindSteamLibraries())
        {
            var folder = Path.Combine(root, "steamapps");
            if (!Directory.Exists(folder)) continue;
            try
            {
                foreach (var path in Directory.EnumerateFiles(folder, "appmanifest_*.acf"))
                {
                    if (new FileInfo(path).Length > 262144) continue;
                    var text = File.ReadAllText(path);
                    if (ReadSteamTransfer(text) is { } transfer) transfers.Add(transfer);
                    else if (previous is not null && ParseSteamManifest(text)?.Id == previous &&
                        Regex.IsMatch(text, "\"StateFlags\"\\s+\"4\""))
                        complete = true;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        return (true, transfers.OrderByDescending(row => row.Received > 0).ThenByDescending(row => row.Received).FirstOrDefault(), complete);
    }

    private async Task RefreshSteamDownloads()
    {
        if (closing || verify || !settings.TrackSteamDownloads || checkingSteamDownloads || DateTimeOffset.Now < nextSteamSample) return;
        checkingSteamDownloads = true;
        nextSteamSample = DateTimeOffset.Now.AddSeconds(5);
        var previous = steamTransfer;
        try
        {
            var result = await Task.Run(() => SteamDownloads(previous?.Id));
            if (closing || !settings.TrackSteamDownloads) return;
            var now = DateTimeOffset.Now;
            var current = result.Active;
            steamBytesPerSecond = previous is not null && current is not null && previous.Id == current.Id
                ? Math.Max(0, current.Received - previous.Received) / Math.Max(1, (now - previousSteamSample).TotalSeconds) : 0;
            previousSteamSample = now;
            steamTransfer = current;
            if (result.PreviousComplete && previous is not null)
            {
                readySteamGame = previous;
                Announce($"Steam: «{previous.Name}» готова");
            }
            if (!result.SteamRunning) readySteamGame = null;
            Refresh();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException) { }
        finally { checkingSteamDownloads = false; }
    }

    private string? SteamProgressText()
    {
        if (!settings.TrackSteamDownloads || steamTransfer is not { } current) return null;
        if (current.Received == current.Total) return $"{current.Name} · установка файлов";
        var percentage = 100.0 * current.Received / current.Total;
        var speed = steamBytesPerSecond > 0 ? $" · {steamBytesPerSecond / 1048576:0.0} МБ/с" : "";
        return $"{current.Name} · {percentage:0.#}%{speed}";
    }

    private void PlayCompletedSteamGame()
    {
        if (readySteamGame is null) return;
        try { Desktop.Open($"steam://rungameid/{readySteamGame.Id}"); }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        { Announce("Не удалось открыть игру в Steam."); }
    }
}
