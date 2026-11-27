using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Aura;

internal sealed partial class Island
{
    private bool alarmRinging;
    private WaveStream? customAudio;
    private WaveOutEvent? customOutput;
    private DispatcherTimer? soundPreview;

    private void RingTimer(string message)
    {
        alarmRinging = true;
        if (!verify)
        {
            try
            {
                PlayAlarmSound();
            }
            catch (Exception error) when (error is InvalidOperationException or IOException or TimeoutException)
            {
                Announce("Не удалось воспроизвести сигнал таймера");
            }
            tray?.ShowBalloonTip(6500, settings.Name, message + ". Нажми на островок, чтобы выключить звук.",
                System.Windows.Forms.ToolTipIcon.Info);
        }
        Announce(message);
    }

    private void StopTimerAlarm()
    {
        if (!alarmRinging) return;
        alarmRinging = false;
        StopAlarmSound();
        Announce("Сигнал выключен");
    }

    private void ConfigureAlarmSound(FrameworkElement view)
    {
        var label = At<TextBlock>(view, "AlarmSoundName");
        void DescribeSound() => label.Text = settings.TimerSoundPath.Length == 0 ? "Стандартный сигнал" :
            Path.GetFileName(settings.TimerSoundPath);
        DescribeSound();
        var volume = At<Slider>(view, "AlarmVolume");
        var volumeLabel = At<TextBlock>(view, "AlarmVolumeLabel");
        volume.Value = Math.Clamp(settings.TimerVolume, 0, 100);
        volumeLabel.Text = $"{volume.Value:0}%";
        volume.ValueChanged += (_, change) =>
        {
            settings.TimerVolume = (int)change.NewValue;
            volumeLabel.Text = $"{settings.TimerVolume}%";
            if (customOutput is not null) customOutput.Volume = AlarmVolume;
            Save();
        };
        Bind(view, "PickAlarmSound", () =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Аудио (*.mp3;*.wav;*.m4a;*.aac;*.aiff)|*.mp3;*.wav;*.m4a;*.aac;*.aiff"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                using var probe = new AudioFileReader(dialog.FileName);
                if (probe.Length == 0) throw new InvalidDataException();
                settings.TimerSoundPath = dialog.FileName;
                Save();
                DescribeSound();
                if (alarmRinging) PlayAlarmSound();
                Announce("Свой звук таймера сохранён");
            }
            catch (Exception) { Announce("Не удалось прочитать этот аудиофайл"); }
        });
        Bind(view, "DefaultAlarmSound", () =>
        {
            settings.TimerSoundPath = "";
            Save();
            DescribeSound();
            if (alarmRinging) PlayAlarmSound();
        });
        var preview = Bind(view, "PreviewAlarmSound", () =>
        {
            if (alarmRinging) { Announce("Таймер уже звучит"); return; }
            if (soundPreview?.IsEnabled == true)
            {
                StopAlarmSound();
                return;
            }
            try
            {
                PlayAlarmSound();
                if (soundPreview is null)
                {
                    soundPreview = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
                    soundPreview.Tick += (_, _) => { if (!alarmRinging) StopAlarmSound(); };
                }
                soundPreview.Start();
            }
            catch (Exception) { Announce("Не удалось воспроизвести звук"); }
        });
        System.Windows.Automation.AutomationProperties.SetName(preview, "Проверить или остановить прослушивание звука");
    }

    private void PlayAlarmSound()
    {
        StopAlarmSound();
        if (settings.TimerSoundPath.Length > 0)
        {
            try
            {
                StartAlarmOutput(new AudioFileReader(settings.TimerSoundPath));
                return;
            }
            catch (Exception)
            {
                StopAlarmSound();
                if (!alarmRinging) throw;
                Announce("Свой звук недоступен. Включён стандартный сигнал.");
            }
        }
        StartAlarmOutput(new WaveFileReader(CreateTimerSound()));
    }

    private float AlarmVolume => Math.Clamp(settings.TimerVolume, 0, 100) / 100f;

    private void StartAlarmOutput(WaveStream audio)
    {
        customAudio = audio;
        try
        {
            if (audio.Length == 0) throw new InvalidDataException();
            customOutput = new WaveOutEvent();
            var samples = audio is ISampleProvider provider ? provider : audio.ToSampleProvider();
            customOutput.Init(new SampleToWaveProvider(new LoopingAudio(audio, samples)));
            customOutput.Volume = AlarmVolume;
            customOutput.Play();
        }
        catch
        {
            StopAlarmSound();
            throw;
        }
    }

    private void StopAlarmSound()
    {
        soundPreview?.Stop();
        customOutput?.Stop();
        customOutput?.Dispose();
        customOutput = null;
        customAudio?.Dispose();
        customAudio = null;
    }

    private sealed class LoopingAudio(WaveStream source, ISampleProvider samples) : ISampleProvider
    {
        public WaveFormat WaveFormat => samples.WaveFormat;

        public int Read(float[] buffer, int offset, int count)
        {
            var total = 0;
            while (total < count)
            {
                var read = samples.Read(buffer, offset + total, count - total);
                total += read;
                if (read != 0) continue;
                if (source.Position == 0) break;
                source.Position = 0;
            }
            return total;
        }
    }

    private static MemoryStream CreateTimerSound()
    {
        const int rate = 22050;
        const int samples = rate * 2;
        var timerAudio = new MemoryStream();
        using (var writer = new BinaryWriter(timerAudio, System.Text.Encoding.ASCII, true))
        {
            writer.Write("RIFF"u8);
            writer.Write(36 + samples * 2);
            writer.Write("WAVEfmt "u8);
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(rate);
            writer.Write(rate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write("data"u8);
            writer.Write(samples * 2);
            for (var index = 0; index < samples; index++)
            {
                var t = (double)index / rate;
                var beat = t < .35 ? t : t is >= .5 and < .85 ? t - .5 : -1;
                var level = beat >= 0 ? Math.Min(1, Math.Min(beat * 45, (.35 - beat) * 9)) : 0;
                var pitch = t < .5 ? 660 : 880;
                writer.Write((short)(level * 8200 * Math.Sin(2 * Math.PI * pitch * t)));
            }
        }
        timerAudio.Position = 0;
        return timerAudio;
    }
}



