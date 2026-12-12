using System;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace Aura;

internal sealed partial class Island
{
    private static bool TryVolumePhrase(string command, out int value, out bool absolute, out bool system)
    {
        system = Regex.IsMatch(command, @"\b(?:громкость компьютера|системн\w* громкость|общую громкость)\b");
        var number = Regex.Match(command, @"\b(\d{1,3})(?:\s|$)");
        var lower = Regex.IsMatch(command, @"\b(?:потише|тише|уменьши|понизь|убавь|quieter|lower)\b");
        var higher = Regex.IsMatch(command, @"\b(?:погромче|громче|увеличь|повысь|прибавь|louder|raise)\b");
        var spoken = Voice.TryReadSpokenPercent(command, out var percentage);
        absolute = (number.Success || spoken) && !((lower || higher) && command.Contains(" на ", StringComparison.Ordinal));
        value = number.Success ? Math.Clamp(int.Parse(number.Groups[1].Value), 0, 100) : spoken ? Math.Clamp(percentage, 0, 100) : 10;
        if (!absolute && lower) value = -value;
        return Regex.IsMatch(command, @"^(?:сделай |поставь |установи |выставь |потише|тише|погромче|громче|уменьши|понизь|убавь|увеличь|повысь|прибавь|set |lower |raise |volume)") &&
            ((lower || higher) || absolute && Regex.IsMatch(command, @"громкост|volume"));
    }

    private bool TryMusicVolumeCommand(string command, long current)
    {
        if (!TryVolumePhrase(command, out var value, out var absolute, out var system)) return false;
        ShowCommandResult(AdjustVolume(value, absolute, system), current);
        return true;
    }

    private Task<string> AdjustVolume(int value, bool absolute = false, bool system = false)
    {
        if (verify) return Task.FromResult($"Громкость: {value}");
        var browser = BrowserAudioOnly ? audibleBrowser : BrowserName(mediaSession?.SourceAppUserModelId ?? "");
        return Task.Run(() =>
        {
            using var devices = new MMDeviceEnumerator();
            using var speaker = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            float Change(float current) => Math.Clamp(absolute ? value / 100f : current + value / 100f, 0, 1);
            if (system)
            {
                var volume = speaker.AudioEndpointVolume;
                volume.MasterVolumeLevelScalar = Change(volume.MasterVolumeLevelScalar);
                return $"Громкость компьютера: {volume.MasterVolumeLevelScalar:P0}.";
            }

            var sessions = speaker.AudioSessionManager.Sessions;
            var best = -1;
            var loudest = -1f;
            for (int index = 0; index < sessions.Count; index++)
            {
                using var session = sessions[index];
                if (session.State != AudioSessionState.AudioSessionStateActive || session.IsSystemSoundsSession) continue;
                try
                {
                    using var process = Process.GetProcessById((int)session.GetProcessID);
                    var name = Voice.Normalize(process.ProcessName);
                    var matches = browser.Length != 0 ? BrowserName(process.ProcessName) == browser :
                        name is "яндекс музыка" or "y music" || BrowserName(process.ProcessName).Length != 0;
                    var peak = session.AudioMeterInformation.MasterPeakValue;
                    if (!matches || peak <= loudest) continue;
                    best = index;
                    loudest = peak;
                }
                catch (Exception error) when (error is ArgumentException or InvalidOperationException or
                    System.Runtime.InteropServices.COMException) { }
            }
            if (best < 0) return "Не нашёл активный плеер для изменения громкости.";
            using var selected = sessions[best];
            var control = selected.SimpleAudioVolume;
            control.Volume = Change(control.Volume);
            return $"Громкость музыки: {control.Volume:P0}.";
        });
    }
}
