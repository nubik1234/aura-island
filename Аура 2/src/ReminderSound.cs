using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using NAudio.Wave;

namespace Aura;

internal sealed partial class Island
{
    private static readonly (string Label, int[] Notes)[] ReminderTones =
    {
        ("Капли", new[] { 72, 76, 79 }),
        ("Колокольчик", new[] { 79, 83, 86 }),
        ("Рассвет", new[] { 60, 64, 67, 72 }),
        ("Космос", new[] { 64, 71, 76, 74 }),
        ("Тихий сигнал", new[] { 67, 67 }),
        ("Мягкое пианино", new[] { 65, 69, 72 }),
        ("Мелодия", new[] { 69, 72, 76, 81 }),
        ("Сумерки", new[] { 72, 69, 64 })
    };
    private WaveOutEvent? reminderOutput;
    private WaveStream? reminderAudio;

    private void ConfigureReminderSounds(FrameworkElement view,Action? refresh=null)
    {
        var tones = At<ComboBox>(view, "ReminderTone");
        var names = Array.ConvertAll(ReminderTones, tone => tone.Label);
        tones.ItemsSource = File.Exists(settings.ReminderSoundPath)
            ? new[] { "Свой: " + Path.GetFileName(settings.ReminderSoundPath) }.Concat(names).ToArray() : names;
        var custom = File.Exists(settings.ReminderSoundPath);
        tones.SelectedIndex = custom ? 0 : Math.Clamp(settings.ReminderTone, 0, ReminderTones.Length - 1);
        tones.SelectionChanged += (_, _) =>
        {
            var index = tones.SelectedIndex - (custom ? 1 : 0);
            if (index < 0) return;
            settings.ReminderTone = index;
            settings.ReminderSoundPath = "";
            Save();
            if(refresh!=null)refresh();else Navigate("Заметки");
        };
        var slider = At<Slider>(view, "ReminderVolume");
        var label = At<TextBlock>(view, "ReminderVolumeText");
        slider.Value = Math.Clamp(settings.ReminderVolume, 0, 100);
        label.Text = $"{slider.Value:0}%";
        slider.ValueChanged += (_, _) =>
        {
            settings.ReminderVolume = (int)Math.Round(slider.Value);
            label.Text = $"{settings.ReminderVolume}%";
            if (reminderOutput is not null) reminderOutput.Volume = settings.ReminderVolume / 100f;
            Save();
        };
        Bind(view, "PreviewReminder", PlayReminderSound);
        Bind(view, "PickReminderSound", () =>
        {
            var picker = new Microsoft.Win32.OpenFileDialog { Filter = "Аудио|*.wav;*.mp3;*.aiff;*.m4a;*.wma|Все файлы|*.*" };
            if (picker.ShowDialog(this) != true) return;
            try
            {
                using var audio = new AudioFileReader(picker.FileName);
                if (audio.Length == 0) { Announce("В файле нет звука"); return; }
                settings.ReminderSoundPath = picker.FileName;
                Save();
                if(refresh!=null)refresh();else Navigate("Заметки");
            }
            catch (Exception) { Announce("Не удалось открыть звуковой файл"); }
        });
    }

    private void PlayReminderSound()
    {
        if (verify || settings.ReminderVolume <= 0) return;
        StopReminderSound();
        try
        {
            reminderAudio = File.Exists(settings.ReminderSoundPath)
                ? new AudioFileReader(settings.ReminderSoundPath)
                : new WaveFileReader(BuildReminderTone(ReminderTones[Math.Clamp(settings.ReminderTone, 0,
                    ReminderTones.Length - 1)].Notes));
            reminderOutput = new WaveOutEvent { Volume = Math.Clamp(settings.ReminderVolume, 0, 100) / 100f };
            reminderOutput.Init(reminderAudio);
            reminderOutput.Play();
        }
        catch (Exception) { StopReminderSound(); }
    }

    private void StopReminderSound()
    {
        reminderOutput?.Dispose();
        reminderAudio?.Dispose();
        reminderOutput = null;
        reminderAudio = null;
    }

    private static MemoryStream BuildReminderTone(int[] notes)
    {
        const int rate = 22050;
        const int step = rate / 7;
        const int tail = rate / 3;
        var samples = new double[step * notes.Length + tail];
        for (var index = 0; index < notes.Length; index++)
        {
            var pitch = 440 * Math.Pow(2, (notes[index] - 69) / 12d);
            for (var i = 0; i < tail; i++)
            {
                var time = i / (double)rate;
                var phase = 2 * Math.PI * pitch * time;
                var envelope = Math.Min(i / 100d, 1) * Math.Exp(-13 * time);
                samples[index * step + i] += envelope * (Math.Sin(phase) + .22 * Math.Sin(2 * phase));
            }
        }
        var wave = new MemoryStream();
        using var writer = new BinaryWriter(wave, System.Text.Encoding.ASCII, true);
        writer.Write("RIFF"u8); writer.Write(36 + samples.Length * 2); writer.Write("WAVEfmt "u8);
        writer.Write(16); writer.Write((short)1); writer.Write((short)1); writer.Write(rate);
        writer.Write(rate * 2); writer.Write((short)2); writer.Write((short)16);
        writer.Write("data"u8); writer.Write(samples.Length * 2);
        foreach (var sample in samples) writer.Write((short)(sample * 9000));
        wave.Position = 0;
        return wave;
    }
}
