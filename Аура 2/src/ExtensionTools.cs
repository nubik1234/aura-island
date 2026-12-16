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
        if(!opened || !IsVisible)Reveal();
        var board=new StackPanel();
        var export=Chip("Сохранить PNG",()=>{});
        board.Children.Add(Pair23(Chip("←   Итоги дня",()=>Navigate("Итоги")),export));
        var days=Enumerable.Range(0,7).Select(i=>DateTime.Today.AddDays(i-6))
            .Select(d=>(Date:d,Data:settings.Days.GetValueOrDefault(d.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)))).ToArray();
        var culture=CultureInfo.GetCultureInfo("ru-RU");
        var values=days.Select(x=>x.Data?.Apps.Values.Sum()??0).ToArray();
        var maximum=Math.Max(1,values.Max());
        var body=new StackPanel();
        var chart=Glass23(body,0,18);board.Children.Add(chart);
        body.Children.Add(Pair23(Txt23("Последние 7 дней",18,"ink",true),Txt23(days[0].Date.ToString("dd MMM",culture)+"   –   "+DateTime.Today.ToString("dd MMM",culture),13,"soft")));
        body.Children.Add(Pair23(Txt23(Format(TimeSpan.FromSeconds(values.Sum())),31,"#FFFFFF",true),Txt23("Треков   "+days.Sum(d=>d.Data?.Tracks??0)+"     Снимков   "+days.Sum(d=>d.Data?.Screenshots??0),13,"soft")));
        var bars=new System.Windows.Controls.Primitives.UniformGrid{Columns=7,Margin=new Thickness(0,10,0,10)};
        body.Children.Add(bars);
        var detail=new StackPanel();body.Children.Add(detail);
        var columns=new Border[7];
        void Details(int index){
            for(int j=0;j<7;j++)columns[j].Background=Paint23(index==j?"selection":"#0EFFFFFF");
            detail.Children.Clear();
            var day=days[index];
            detail.Children.Add(Pair23(Txt23(day.Date.ToString("dddd, d MMMM",culture),16,"#FFFFFF",true),Txt23(Format(TimeSpan.FromSeconds(values[index])),17,Hues23[1],true)));
            if(day.Data==null||values[index]==0){detail.Children.Add(Txt23("В этот день нет записей",14,"soft"));return;}
            int n=0;
            foreach(var app in day.Data.Apps.OrderByDescending(a=>a.Value)){
                var line=new DockPanel{Margin=new Thickness(0,11,0,1)};
                var art=new Image{Source=ResolveAppIcon(app.Key),Width=25,Height=25,Margin=new Thickness(0,0,10,0)};
                line.Children.Add(art);
                var time=Txt23(Format(TimeSpan.FromSeconds(app.Value)),13,"ink");
                DockPanel.SetDock(time,Dock.Right);line.Children.Add(time);
                var box=new StackPanel{Margin=new Thickness(0,0,14,0)};
                box.Children.Add(Txt23(FriendlyName(app.Key),14,"#FFFFFF",true));
                box.Children.Add(new RevealBar{Height=5,Margin=new Thickness(0,5,0,0),TrackBrush=Paint23("#20FFFFFF"),FillBrush=Paint23(Hues23[n%6]),Fraction=(double)app.Value/values[index]});
                line.Children.Add(box);detail.Children.Add(line);Arrive23(line,Math.Min(6,n++)*65);
            }
        }
        for(int j=0;j<7;j++){
            int i=j;var s=new StackPanel();
            var title=Txt23(values[i]==0?"·":TimeSpan.FromSeconds(values[i]).ToString(@"hh\:mm"),12,"ink");
            title.HorizontalAlignment=HorizontalAlignment.Center;s.Children.Add(title);
            var track=new Grid{Height=76,Margin=new Thickness(2,7,2,7)};
            var bar=new Border{VerticalAlignment=VerticalAlignment.Bottom,Height=Math.Max(3,76d*values[i]/maximum),CornerRadius=new CornerRadius(8),Width=22,
                Background=new LinearGradientBrush(tints23[i==6?3:0].Color,deep23.Color,90)};
            track.Children.Add(bar);s.Children.Add(track);Grow23(bar,70*i,true);
            var label=Txt23(days[i].Date.ToString("ddd",culture),13,"soft",true);label.HorizontalAlignment=HorizontalAlignment.Center;s.Children.Add(label);
            columns[i]=new Border{Child=s,Margin=new Thickness(2),Padding=new Thickness(0,7,0,7),CornerRadius=new CornerRadius(12)};
            bars.Children.Add(Bare23(columns[i],()=>Details(i)));
        }
        Details(6);
        Navigate("Итоги");page.Visibility=Visibility.Collapsed;
        inlineTool.Content=weeklyPanel=new Border{Child=board};inlineTool.Visibility=Visibility.Visible;
        Arrive23(chart);scroller.ScrollToTop();
        var dialog=this;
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
