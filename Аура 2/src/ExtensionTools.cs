using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NAudio.CoreAudioApi;

namespace Aura;

internal sealed partial class Island
{
    private Window ShowToolPanel(string title, FrameworkElement content, double width = 480)
    {
        var dialog = new Window
        {
            Title = title, Width = width, SizeToContent = SizeToContent.Height, Content = content,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, Topmost = true, ShowInTaskbar = false
        };
        dialog.Resources.MergedDictionaries.Add(Resources);
        dialog.SetResourceReference(BackgroundProperty, "ThemeTile");
        dialog.Show();
        return dialog;
    }

    private void ShowWeeklyReport()
    {
        var board = new StackPanel { Margin = new Thickness(18), Width = 440 };
        var chart = new StackPanel { Width = 440, Margin = new Thickness(0, 0, 0, 8), Background = (Brush)Resources["ThemeTop"] };
        board.Children.Add(chart);
        var days = Enumerable.Range(0, 7).Select(offset => DateTime.Today.AddDays(offset - 6))
            .Select(date => (Date: date, Data: settings.Days.GetValueOrDefault(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))).ToArray();
        var culture = CultureInfo.GetCultureInfo("ru-RU");
        var maximum = Math.Max(1, days.Max(item => item.Data?.Apps.Values.Sum() ?? 0));
        void Text(string value, double size = 14) => chart.Children.Add(new TextBlock
        {
            Text = value, FontSize = size, Margin = new Thickness(14, 7, 14, 5), Foreground = (Brush)Resources["ThemeInk"]
        });
        Text("Последние 7 дней", 23);
        Text($"Активное время  {Format(TimeSpan.FromSeconds(days.Sum(item => item.Data?.Apps.Values.Sum() ?? 0)))}");
        foreach (var item in days)
        {
            var seconds = item.Data?.Apps.Values.Sum() ?? 0;
            Text($"{item.Date.ToString("ddd, d MMM", culture)}    {Format(TimeSpan.FromSeconds(seconds))}");
            chart.Children.Add(new Border { Background = (Brush)Resources["ThemeMeter"], Height = 6,
                Width = 400 * (double)seconds / maximum, CornerRadius = new CornerRadius(3),
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(14, 0, 0, 2) });
        }
        var stats = days.Where(item => item.Data is not null).Select(item => item.Data!).ToArray();
        Text($"Прослушиваний: {stats.Sum(day => day.TrackPlays.Values.Sum())}    Скриншотов: {stats.Sum(day => day.Screenshots)}");
        var top = stats.SelectMany(day => day.Apps).GroupBy(pair => pair.Key)
            .OrderByDescending(group => group.Sum(pair => pair.Value)).Take(3).Select(group => FriendlyName(group.Key));
        var names = string.Join(", ", top);
        if (names.Length > 0) Text("Чаще всего: " + names);
        var export = new Button { Content = "Сохранить PNG" };
        board.Children.Add(export);
        var dialog = ShowToolPanel("Итоги недели", board, 490);
        export.Click += (_, _) =>
        {
            var save = new Microsoft.Win32.SaveFileDialog { Filter = "PNG|*.png", FileName = "Аура — итоги недели.png" };
            if (save.ShowDialog(dialog) != true) return;
            try
            {
                var image = new RenderTargetBitmap((int)Math.Ceiling(chart.ActualWidth), (int)Math.Ceiling(chart.ActualHeight),
                    96, 96, PixelFormats.Pbgra32);
                image.Render(chart);
                SavePng(image, save.FileName);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { export.Content = "Не удалось сохранить PNG"; }
        };
    }

    private static void SavePng(BitmapSource image, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var output = File.Create(path);
        encoder.Save(output);
    }

    private static void WithAudioSessions(Action<AudioSessionControl> action)
    {
        using var devices = new MMDeviceEnumerator();
        using var speaker = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        var sessions = speaker.AudioSessionManager.Sessions;
        for (var index = 0; index < sessions.Count; index++)
        {
            using var session = sessions[index];
            if (session.GetProcessID != 0 && !session.IsSystemSoundsSession)
                action(session);
        }
    }

    private void ShowAppMixer()
    {
        var list = new StackPanel { Margin = new Thickness(15) };
        var refresh = new Button { Content = "Обновить список" };
        var entries = new StackPanel();
        list.Children.Add(refresh);
        list.Children.Add(new ScrollViewer { MaxHeight = 350, Content = entries });
        var openWindows = new Button { Content = "Микшер Windows" };
        openWindows.Click += (_, _) => TryPcUtilityCommand("открой микшер громкости");
        list.Children.Add(openWindows);
        void Fill()
        {
            entries.Children.Clear();
            var shown = new HashSet<uint>();
            try
            {
                WithAudioSessions(session =>
                {
                    uint pid = session.GetProcessID;
                    if (!shown.Add(pid)) return;
                    string label;
                    try { using var process = Process.GetProcessById((int)pid); label = process.ProcessName; }
                    catch (ArgumentException) { return; }
                    var title = new TextBlock { Text = label };
                    title.SetResourceReference(TextBlock.ForegroundProperty, "ThemeInk");
                    entries.Children.Add(title);
                    var slider = new Slider { Minimum = 0, Maximum = 100, Value = session.SimpleAudioVolume.Volume * 100 };
                    slider.ValueChanged += (_, _) =>
                    {
                        try
                        {
                            WithAudioSessions(item =>
                            {
                                if (item.GetProcessID == pid) item.SimpleAudioVolume.Volume = (float)slider.Value / 100;
                            });
                        }
                        catch (Exception error) when (error is COMException or InvalidOperationException) { slider.IsEnabled = false; }
                    };
                    entries.Children.Add(slider);
                });
            }
            catch (Exception error) when (error is COMException or InvalidOperationException) { }
            if (entries.Children.Count == 0) entries.Children.Add(new TextBlock { Text = "Нет аудиосеансов на основном выходе.", Foreground = Brushes.White });
        }
        refresh.Click += (_, _) => Fill();
        Fill();
        ShowToolPanel("Громкость приложений", list);
    }

    private void EditScreenshot()
    {
        var open = new Microsoft.Win32.OpenFileDialog { Filter = "Снимки PNG и JPEG|*.png;*.jpg;*.jpeg" };
        if (open.ShowDialog(this) != true) return;
        BitmapImage bitmap;
        try
        {
            bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(open.FileName);
            bitmap.EndInit();
        }
        catch (Exception error) when (error is IOException or FormatException or NotSupportedException)
        { Announce("Не удалось открыть снимок."); return; }
        var scale = Math.Min(1, Math.Min(700.0 / bitmap.PixelWidth, 445.0 / bitmap.PixelHeight));
        var field = new Canvas { Width = bitmap.PixelWidth * scale, Height = bitmap.PixelHeight * scale, ClipToBounds = true };
        field.Children.Add(new Image { Source = bitmap, Width = field.Width, Height = field.Height, Stretch = Stretch.Fill });
        var box = new System.Windows.Shapes.Rectangle { Stroke = Brushes.White, StrokeThickness = 2,
            Fill = new SolidColorBrush(Color.FromArgb(48, 150, 100, 255)), IsHitTestVisible = false };
        field.Children.Add(box);
        var panel = new StackPanel { Margin = new Thickness(14) };
        panel.Children.Add(field);
        var save = new Button { Content = "Сохранить обрезанную копию", IsEnabled = false };
        panel.Children.Add(save);
        var dialog = ShowToolPanel("Редактор снимка", panel, Math.Max(330, field.Width + 48));
        Point start = default;
        Rect selection = Rect.Empty;
        field.MouseLeftButtonDown += (_, e) => { start = e.GetPosition(field); field.CaptureMouse(); };
        field.MouseMove += (_, e) =>
        {
            if (!field.IsMouseCaptured) return;
            var point = e.GetPosition(field);
            selection = new Rect(start, new Point(Math.Clamp(point.X, 0, field.Width), Math.Clamp(point.Y, 0, field.Height)));
            Canvas.SetLeft(box, selection.X);
            Canvas.SetTop(box, selection.Y);
            box.Width = selection.Width;
            box.Height = selection.Height;
            save.IsEnabled = selection.Width >= 2 && selection.Height >= 2;
        };
        field.MouseLeftButtonUp += (_, _) => field.ReleaseMouseCapture();
        save.Click += (_, _) =>
        {
            var output = new Microsoft.Win32.SaveFileDialog { Filter = "PNG|*.png", FileName = Path.GetFileNameWithoutExtension(open.FileName) + " — обрезка.png" };
            if (output.ShowDialog(dialog) != true) return;
            if (Path.GetFullPath(output.FileName).Equals(Path.GetFullPath(open.FileName), StringComparison.OrdinalIgnoreCase))
            { save.Content = "Выбери другое имя для копии"; return; }
            var x = (int)(selection.X / scale);
            var y = (int)(selection.Y / scale);
            var w = Math.Min(bitmap.PixelWidth - x, (int)(selection.Width / scale));
            var h = Math.Min(bitmap.PixelHeight - y, (int)(selection.Height / scale));
            try { SavePng(new CroppedBitmap(bitmap, new Int32Rect(x, y, w, h)), output.FileName); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { save.Content = "Не удалось сохранить снимок"; }
        };
    }
}
