using System;
using System.Diagnostics;
using System.Linq;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace Aura;

internal sealed partial class Island
{
    private string mediaSourceLabel = "", audibleBrowser = "";
    private DateTimeOffset audibleUntil;
    private bool mediaVideo, audibleMetadata;
    private bool BrowserAudioOnly => audibleBrowser.Length > 0 && DateTimeOffset.Now < audibleUntil && !playing && !audibleMetadata;

    private static string BrowserName(string identity)
    {
        if (identity.Contains("yandexmusic", StringComparison.OrdinalIgnoreCase) ||
            identity.Contains("yandex.desktop.music", StringComparison.OrdinalIgnoreCase) ||
            identity.Contains("яндекс музыка", StringComparison.OrdinalIgnoreCase)) return "";
        if (identity.Contains("yandex", StringComparison.OrdinalIgnoreCase) ||
            identity.Equals("browser", StringComparison.OrdinalIgnoreCase) ||
            identity.Equals("browser.exe", StringComparison.OrdinalIgnoreCase)) return "Яндекс Браузер";
        if (identity.Contains("msedge", StringComparison.OrdinalIgnoreCase) ||
            identity.StartsWith("Microsoft.MicrosoftEdge", StringComparison.OrdinalIgnoreCase)) return "Microsoft Edge";
        if (identity.Contains("chrome", StringComparison.OrdinalIgnoreCase)) return "Google Chrome";
        if (identity.Contains("firefox", StringComparison.OrdinalIgnoreCase) ||
            identity.Contains("mozilla", StringComparison.OrdinalIgnoreCase)) return "Firefox";
        if (identity.Contains("opera", StringComparison.OrdinalIgnoreCase)) return "Opera";
        if (identity.Contains("vivaldi", StringComparison.OrdinalIgnoreCase)) return "Vivaldi";
        if (identity.Contains("brave", StringComparison.OrdinalIgnoreCase)) return "Brave";
        return "";
    }

    private void ProbeBrowserAudio()
    {
        var strongest = "";
        float peak = .0015f;
        try
        {
            using var devices = new MMDeviceEnumerator();
            foreach (var speaker in devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                using (speaker)
                {
                    try
                    {
                        var sessions = speaker.AudioSessionManager.Sessions;
                        for (var index = 0; index < sessions.Count; index++)
                        {
                            using var session = sessions[index];
                            try
                            {
                                if (session.State != AudioSessionState.AudioSessionStateActive || session.IsSystemSoundsSession) continue;
                                var level = session.AudioMeterInformation?.MasterPeakValue ?? 0;
                                if (level <= peak) continue;
                                using var process = Process.GetProcessById((int)session.GetProcessID);
                                var label = BrowserName(process.ProcessName);
                                if (label.Length == 0) continue;
                                strongest = label;
                                peak = level;
                            }
                            catch (Exception error) when (error is ArgumentException or InvalidOperationException or
                                System.Runtime.InteropServices.COMException or NotSupportedException) { }
                        }
                    }
                    catch (Exception error) when (error is System.Runtime.InteropServices.COMException or InvalidOperationException) { }
                }
            }
        }
        catch (Exception error) when (error is System.Runtime.InteropServices.COMException or InvalidOperationException) { }
        if (strongest.Length == 0) return;
        audibleBrowser = strongest;
        audibleUntil = DateTimeOffset.Now.AddSeconds(5);
    }

    private string MediaTitle =>
        BrowserBridgeActive ? browserTrack :
        BrowserAudioOnly ? $"Воспроизведение · {audibleBrowser}" :
        track.Length > 0 ? track :
        playing && mediaSourceLabel.Length > 0 ? $"Воспроизведение · {mediaSourceLabel}" :
        playing ? (mediaVideo ? "Воспроизводится видео" : "Воспроизведение") : "Нет активного плеера";

    private string MediaSubtitle => BrowserBridgeActive
        ? string.Join(" · ", new[] { browserArtist, browserVideo ? "YouTube" : "Яндекс Музыка" }
            .Where(label => label.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        : BrowserAudioOnly ? "Браузер воспроизводит звук · название недоступно" :
        mediaSourceLabel.Length > 0
        ? string.Join(" · ", new[] { artist, mediaVideo ? "Видео" : "", mediaSourceLabel }
            .Where(value => value.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase))
        : artist.Length > 0 ? artist : playing ? "Медиа Windows" : "Запусти музыку или видео";

}

