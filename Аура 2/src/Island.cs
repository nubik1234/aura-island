using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Aura;

internal sealed partial class Island : Window
{
    private const double Wide = 1020, Tall = 686, Small = 252, Short = 43;
    private readonly bool verify;
    private readonly Preferences settings;
    private readonly Border shell;
    private readonly Grid layers = new();
    private readonly Border shade = new(){ Background=Paint("#B5090815"),IsHitTestVisible=false };
    private readonly Atmosphere atmosphere = new();
    private TextBlock? weatherGlyph, temperatureLabel, activityTime, activityTitle, activityDetail, mediaPosition, mediaLength;
    private readonly FrameworkElement panel, pill;
    private readonly ContentControl page;
    private readonly Grid rail;
    private readonly ScrollViewer scroller;
    private readonly TextBlock compactTitle, compactInfo, brandName;
    private readonly Image compactBadge;
    private readonly MusicWave compactWave;
    private readonly DispatcherTimer ticker = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer mediaTicker = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly Forms.NotifyIcon? tray;
    private readonly System.Drawing.Icon? trayArtwork;
    private readonly Stopwatch stopwatch = new(), timer = new(), focus = new(), uptime = Stopwatch.StartNew();
    private readonly Dictionary<string, int> focusApps = new();
    private readonly Dictionary<string, BitmapSource?> appIcons = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string Name, string Icon, Button Button)> navigation = new();
    private TimeSpan timerLength = TimeSpan.FromMinutes(5);
    private bool timerSet, showStopwatch, pomodoro, pomodoroBreak;
    private bool opened, hiddenByUser, capturing, closing, voiceStarting, wakePending, transitioning;
    private int animationId;
    private double compactWidth = Small;
    private long trackedSecond;
    private DateTimeOffset bannerUntil, wakeUntil;
    private string banner = "", screen = "Обзор";
    private TextBlock? clockLabel, detailLabel, timeLabel, statusLabel, trackLabel, artistLabel, focusLabel, weatherLabel;
    private Image? cover, playIcon;
    private Slider? seek;
    private MusicWave? wave;
    private TextBox? minutesBox, secondsBox;
    private Button? micButton, stopAlarmButton;
    private TextBlock? micText;
    private Voice? voice;

    public Island(bool verify)
    {
        this.verify = verify;
        settings = verify ? new() { Name = "Аура" } : Preferences.Load();
        settings.ImportLegacyNote();
        RememberWeatherCity(settings.City);
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Aura;component/Surface.xaml", UriKind.Relative) });
        Title = "Аура 2";
        Icon = Art("aura-desktop");
        Width = Small;
        Height = Short;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        FontFamily = new FontFamily("Segoe UI");
        UseLayoutRounding = true;
        shell = new Border { CornerRadius = new CornerRadius(26), BorderThickness = new Thickness(0),
            ClipToBounds = true, Child = layers };
        

        panel = View("Shell");
        pill = View("Pill");
        panel.Visibility = Visibility.Collapsed;
        layers.Children.Add(shade);
        layers.Children.Add(atmosphere);
        layers.Children.Add(panel);
        layers.Children.Add(pill);
        compactTitle = At<TextBlock>(pill, "Title");
        compactInfo = At<TextBlock>(pill, "Info");
        compactBadge = At<Image>(pill, "Badge");
        compactWave = At<MusicWave>(pill, "Pulse");
        InitStage();
        pill.Cursor = Cursors.Hand;
        ((Panel)pill).Background = Brushes.Transparent;
        pill.MouseLeftButtonUp += (_, _) => { if (alarmRinging) StopTimerAlarm(); else SetOpen(true); };
        brandName = At<TextBlock>(panel, "BrandName");
        At<Image>(panel, "Brand").Source = ThemedIcon("aura");
        page = At<ContentControl>(panel, "View");
        scroller = At<ScrollViewer>(panel, "Scroller");
        rail = At<Grid>(panel, "Nav");
        widgetDock = At<StackPanel>(panel, "WidgetDock");
        widgetColumn = At<Grid>(panel, "PageLayout").ColumnDefinitions[1];
        inlineTool = At<ContentControl>(panel, "InlineTool");
        micButton = Bind(panel, "Mic", () => _ = SetVoice(voice is null));
        var microphone = IconLabel("mic", "", out var title);
        micText = title;
        micButton.Content = microphone;
        Bind(panel, "Collapse", () => SetOpen(false)).Content = AssetIcon("collapse");
        foreach (var (name, asset) in new[] { ("Обзор", "home"), ("Время", "timer"),
            ("Фокус", "focus"), ("Итоги", "report"), ("Запуск", "apps"),
            ("Заметки", "notes"), ("Параметры", "settings"), ("Снимки", "camera"), ("Система", "system"), ("Погода", "weather") })
        {
            var button = new Button { Content = IconLabel(asset, name, out _, true), Margin = new Thickness(2),
                Padding = new Thickness(2, 2, 2, 2), ToolTip = name };
            button.Click += (_, _) => Navigate(name);
            System.Windows.Automation.AutomationProperties.SetName(button, name);
            Grid.SetColumn(button, rail.ColumnDefinitions.Count);
            
            Grid.SetColumn(button, 0);
            Grid.SetRow(button, rail.RowDefinitions.Count);
            rail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rail.Children.Add(button);
            navigation.Add((name, asset, button));
        }
        ApplyTheme();
        Navigate("Обзор");

        SizeChanged += (_, _) => Position();
        LocationChanged += (_, _) => PositionAssistant();
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) assistantPopup?.Hide();
        };
        Deactivated += (_, _) => { if (opened && !verify && !inWelcome) SetOpen(false); };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            SetOpen(false);
            e.Handled = true;
        };
        SourceInitialized += (_, _) =>
        {
            var source = (HwndSource)PresentationSource.FromVisual(this);
            source.AddHook(WindowMessage);
            if (!verify)
                HotkeyRegistered = Desktop.RegisterHotKey(source.Handle, 1, 0x4000 | settings.HotkeyModifiers, settings.HotkeyKey);
            if (!verify) RegisterQuickKeys(source.Handle);
            Position();
        };
        awakeTimer.Tick += (_, _) => SetAwake(false);
        dictationKeyTimer.Tick += (_, _) =>
        {
            if (GetAsyncKeyState(0x77) >= 0 || dictationWindow != GetForegroundWindow())
            {
                dictationKeyTimer.Stop();
                dictation?.StopRecording();
            }
        };
        Loaded += (_, _) =>
        {
            if(verify) RestorePinnedWidgets();
            Refresh();
            if (verify) return;
            var firstVisit = !settings.StudioReady;
            if (firstVisit && !Welcome()) { Close(); return; }
            RestorePinnedWidgets();
            if(firstVisit && !opened) SetOpen(true);
            StartExtras();
            ticker.Start();
            mediaTicker.Start();
            StartBrowserBridge();
            _ = RefreshMedia();
            if (settings.City.Length > 0) _ = RefreshWeather(settings.City);
            if (settings.Listen) _ = SetVoice(true);
            if (settings.ReadNotifications) _ = ReadNotifications(false);
            RunSignInRules();
            _ = GetInstalledApps();
        };
        ticker.Tick += (_, _) => Tick();
        mediaTicker.Tick += async (_, _) => await RefreshMedia();
        Closing += (_, _) =>
        {
            closing = true;
            StopPad23();attraction.Stop();StopReading();EndSession();toast2?.Close();
            foreach(var w in new List<Window>(floats.Values))w.Close();
            if (stayAwake) SetAwake(false, announce: false);
            awakeTimer.Stop();
            dictationKeyTimer.Stop();
            dictation?.StopRecording();
            actionSearch?.Close();

            keysTimer?.Stop();
            petTimer.Stop();
            standbyWindow?.Close();

            transferWindow?.Close();
            assistantDismiss?.Stop();
            answerRequest?.Cancel();
            updateTimer?.Stop();
            browserBridge?.Close();
            var popup = assistantPopup;
            assistantPopup = null;
            popup?.Close();
        };
        Closed += (_, _) =>
        {
            speechLifetime.Cancel();
            bilingualSpeech.Dispose();
            localAnswers.Dispose();
            StopAlarmSound();
            ticker.Stop();
            lyricClock.Stop(); lyricCancel?.Cancel();
            mediaTicker.Stop();
            voice?.Dispose();
            StopNotifications();
            StopReminderSound();
            if (tray is not null)
            {
                tray.Visible = false;
                tray.Dispose();
                trayArtwork?.Dispose();
            }
            if (!verify) Save();
        };
        if (verify) return;
        var iconPath = Path.Combine(AppContext.BaseDirectory, "Artwork", "aura-desktop.ico");
        if (File.Exists(iconPath)) trayArtwork = new System.Drawing.Icon(iconPath);
        tray = new Forms.NotifyIcon { Icon = trayArtwork ?? System.Drawing.SystemIcons.Application, Text = settings.Name, Visible = true };
        tray.DoubleClick += (_, _) => Reveal();
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Открыть островок", null, (_, _) => Reveal());
        menu.Items.Add("Скрыть островок", null, (_, _) => { hiddenByUser = true; Hide(); });
        menu.Items.Add("Выход", null, (_, _) => Close());
        menu.Items.Insert(0, new Forms.ToolStripMenuItem("Выключить сигнал таймера", null, (_, _) => StopTimerAlarm()));
        tray.ContextMenuStrip = menu;
        ConfigureUpdates(menu);
    }

    private bool HotkeyRegistered { get; set; }

    private IntPtr WindowMessage(IntPtr hwnd, int msg, IntPtr parameter, IntPtr data, ref bool handled)
    {
        if (msg != Desktop.HotkeyMessage) return IntPtr.Zero;
        var id = parameter.ToInt32();
        if(registered.TryGetValue(id,out var binding)){handled=true;DeckPress(binding);return IntPtr.Zero;}
        if (id is >= 2 and <= 5)
        {
            handled = true;
            switch (id)
            {
                case 2: ShowActionSearch(); break;
                case 3: StartDictation(); break;
                case 4: _ = TranslateSelection(); break;
                case 5: CorrectSelection(); break;
            }
            return IntPtr.Zero;
        }
        if (id != 1) return IntPtr.Zero;
        if (IsVisible)
        {
            hiddenByUser = true;
            SetOpen(false);
            Hide();
        }
        else Reveal();
        handled = true;
        return IntPtr.Zero;
    }

    private DateTimeOffset keepVisibleUntil;

    private void Reveal()
    {
        keepVisibleUntil = DateTimeOffset.Now.AddSeconds(15);
        hiddenByUser = false;
        Show();
        Activate();
        SetOpen(true);
    }

    private void Position()
    {
        var area = IslandWorkArea();
        Left = area.Left + (area.Width - ActualWidth) / 2 + pull.X;
        Top = area.Top + 12 + pull.Y;
        layers.Clip = new RectangleGeometry(new Rect(0, 0, Math.Max(0, ActualWidth-shell.Margin.Left-shell.Margin.Right),
            Math.Max(0, ActualHeight-shell.Margin.Top-shell.Margin.Bottom)), 24, 24);
        PositionAssistant();
        PositionPet();
        PositionWidgets();
    }

    private void SetOpen(bool value)
    {
        if (opened == value) return;
        if(value && attraction.IsEnabled)ResetPull();
        opened = value;
        UpdateWidgetTimers();
        var area = IslandWorkArea();
        var expandedWidth = Math.Min(Wide, Math.Max(Small, area.Width - 24));
        var petRoom = PetsAvailable && settings.Pet > 0 && (settings.PetBelow || area.Width - expandedWidth < 232) ? 108 : 0;
        var expandedHeight = Math.Min(Tall, Math.Max(Short, area.Height - 30 - petRoom));
        transitioning = true;
        var stamp = ++animationId;
        panel.Visibility = pill.Visibility = Visibility.Visible;
        pill.IsHitTestVisible = !value;
        panel.IsHitTestVisible = value;
        Refresh();
        var duration = TimeSpan.FromMilliseconds(settings.PerformanceProfile == 2 ? 1 : value ? 335 : 240);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var width = new DoubleAnimation(Width, value ? expandedWidth : compactWidth, duration) { EasingFunction = ease };
        var height = new DoubleAnimation(Height, value ? expandedHeight : FoldedHeight, duration) { EasingFunction = ease };
        height.Completed += (_, _) =>
        {
            if (stamp != animationId) return;
            transitioning = false;
            Width = value ? expandedWidth : compactWidth;
            Height = value ? expandedHeight : FoldedHeight;
            BeginAnimation(WidthProperty, null);
            BeginAnimation(HeightProperty, null);
            panel.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            pill.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
        };
        BeginAnimation(WidthProperty, width);
        BeginAnimation(HeightProperty, height);
        panel.BeginAnimation(OpacityProperty, new DoubleAnimation(value ? 1 : 0, TimeSpan.FromMilliseconds(165)));
        pill.BeginAnimation(OpacityProperty, new DoubleAnimation(value ? 0 : 1, TimeSpan.FromMilliseconds(135)));
    }

    private static SolidColorBrush Paint(string color) => new((Color)ColorConverter.ConvertFromString(color));
    private readonly Dictionary<string, ImageSource?> assets = new();

    private ImageSource? Art(string name)
    {
        if (assets.TryGetValue(name, out var result)) return result;
        var file = Path.Combine(AppContext.BaseDirectory, "Artwork", name + ".png");
        return assets[name] = File.Exists(file) ? new BitmapImage(new Uri(file)) : null;
    }

    private readonly SolidColorBrush iconTint = Paint("#D9BBFF");
    private readonly LinearGradientBrush iconFinish = new(Color.FromRgb(226, 205, 255), Color.FromRgb(146, 99, 212), 70);
    private readonly Dictionary<string, ImageSource> themedIcons = new(StringComparer.Ordinal);

    private ImageSource? ThemedIcon(string asset, bool onAccent = false)
    {
        var key = onAccent ? asset + ":accent" : asset;
        if (themedIcons.TryGetValue(key, out var cached)) return cached;
        if (InterfaceGlyph(asset) is { } glyph) return themedIcons[key] = DrawInterfaceGlyph(asset, glyph, onAccent);
        var source = Art(asset);
        if (source is null) return null;
        var drawing = new DrawingGroup { OpacityMask = new ImageBrush(source) { Stretch = Stretch.Uniform } };
        drawing.Children.Add(new GeometryDrawing(onAccent ? Paint("#1A1820") : iconFinish, null, new RectangleGeometry(new Rect(0, 0, 24, 24))));
        return themedIcons[key] = new DrawingImage(drawing);
    }

    private Image AssetIcon(string asset) => new()
    {
        Source = ThemedIcon(asset), Width = 22, Height = 22, Stretch = Stretch.Uniform
    };

    private StackPanel IconLabel(string asset, string title, out TextBlock label, bool vertical = false)
    {
        var inside = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal };
        var image = AssetIcon(asset);
        image.Margin = vertical ? new Thickness(0, 0, 0, 2) : new Thickness(0, 0, 5, 0);
        inside.Children.Add(image);
        label = new TextBlock { Text = title, FontSize = vertical ? 10 : 13, VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center };
        inside.Children.Add(label);
        return inside;
    }

    private void ApplyGlassOpacity()
    {
        var opacity = Math.Clamp(settings.Transparency, .20, 1);
        frame2.Opacity = opacity;
        if (assistantPopup is not null) assistantPopup.Opacity = opacity;
    }

    private void ApplyTheme()
    {
        var (tone, glow, accent, button) = settings.Theme switch
        {
            1 => ("#362258", "#8E62D4", "#D4BEFF", "#483764"),
            2 => ("#492248", "#B65D9D", "#FFC3EC", "#633351"),
            3 => ("#102820", "#368B65", "#A9F0C7", "#254E3B"),
            4 => ("#322509", "#B7832C", "#FFE18C", "#59451E"),
            5 => ("#101113", "#545A62", "#E6E8EB", "#323539"),
            6 => ("#101F38", "#3E77BD", "#B6DAFF", "#274868"),
            7 => ("#301317", "#C45053", "#FFC0A5", "#603130"),
            8 => ("#0B2630", "#1A8794", "#A9F6EE", "#214853"),
            9 => ("#1F183B", "#6550BF", "#E1D2FF", "#433367"),
            10 => ("#301A11", "#AB5D2F", "#FFC690", "#57321C"),
            11 => ("#1C2426", "#507E8D", "#D1EEF8", "#33454C"),
            _ => ("#251935", "#8751CC", "#D9BBFF", "#4C335F")
        };
        iconTint.Color = Paint(accent).Color;
        At<AssistantEyes>(pill,"LittleEyes").ApplyColors(Paint(accent),Paint("#171124"));
        iconFinish.GradientStops[0].Color = MixColor(iconTint.Color, Colors.White, .22);
        iconFinish.GradientStops[1].Color = MixColor(iconTint.Color, Paint(glow).Color, .48);
        Resources["ThemeInk"] = new SolidColorBrush(MixColor(iconTint.Color, Colors.White, .78));
        Resources["ThemeDim"] = new SolidColorBrush(MixColor(iconTint.Color, Colors.White, .26));
        Resources["ThemeInkDark"] = Paint("#17171C");
        Resources["ThemeOutline"] = new SolidColorBrush(MixColor(Paint(button).Color, iconTint.Color, .27));
        Resources["ThemeField"] = new LinearGradientBrush(Paint(button).Color, Paint(tone).Color, 90);
        Resources["ThemeAccent"] = Paint(accent);
        Resources["ThemeGlow"] = Paint(glow);
        Resources["ThemeTop"] = new LinearGradientBrush(Paint(glow).Color, Paint(tone).Color, 110);
        Resources["ThemeMeter"] = new LinearGradientBrush(Paint(accent).Color, Paint(glow).Color, 90);
        Resources["ThemeButton"] = Paint(button);
        Resources["ThemeTile"] = Paint(tone);
        var core = Paint(tone).Color;
        var flare = Paint(glow).Color;
        var ink = Paint(accent).Color;
        SyncPalette23(core,flare,ink);
        var design = Math.Clamp(settings.SurfaceDesign, 0, 2);
        var cardBase = design == 2 ? MixColor(core, Colors.Black, .35) : core;
        Brush Gradient(Color start, Color end, double angle) => new LinearGradientBrush(start, end, angle);
        Resources["ThemeCard"] = Gradient(MixColor(cardBase, flare, design == 1 ? .27 : .14), cardBase, 110);
        Resources["ThemeCardEdge"] = new SolidColorBrush(MixColor(core, ink, design == 2 ? .18 : .30));
        Resources["ThemeHero"] = Gradient(MixColor(core, flare, design == 1 ? .75 : .48),
            MixColor(core, design == 2 ? Colors.Black : ink, design == 2 ? .4 : .10), design == 1 ? 28 : 110);
        if (assistantPopup is not null) ApplyAssistantTheme();
        foreach (var item in navigation)
            if (item.Name == screen) item.Button.Background = SelectedTabBrush();
        var drawing = new DrawingGroup();
        var bounds = new RectangleGeometry(new Rect(0, 0, Wide, Tall));
        drawing.Children.Add(new GeometryDrawing(Paint(tone), null, bounds));
        var tinted = settings.Theme != 0;
        ImageSource? backdrop = tinted ? null : Art("surface");
        if (File.Exists(settings.Wallpaper))
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(settings.Wallpaper);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth = 900;
                bitmap.EndInit();
                backdrop = bitmap;
            }
            catch (Exception error) when (error is IOException or ArgumentException or NotSupportedException) { }
        }
        if (backdrop is not null)
            drawing.Children.Add(new GeometryDrawing(new ImageBrush(backdrop)
            { Stretch = Stretch.UniformToFill, Opacity = settings.Theme == 0 ? .94 : .66 }, null, bounds));
        if (tinted)
        {
            var highlight = new RadialGradientBrush
            {
                Center = new Point(.82, .08), GradientOrigin = new Point(.82, .08),
                RadiusX = .95, RadiusY = .95
            };
            highlight.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(glow), 0));
            highlight.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
            drawing.Children.Add(new GeometryDrawing(highlight, null, bounds));
        }
        shell.Background = new DrawingBrush(drawing)
        {
            ViewportUnits = File.Exists(settings.Wallpaper) ? BrushMappingMode.Absolute : BrushMappingMode.RelativeToBoundingBox,
            Viewport = File.Exists(settings.Wallpaper) ? new Rect(0, 0, Wide, Tall) : new Rect(0, 0, 1, 1)
        };
        ApplyGlassOpacity();
    }

    private static Color MixColor(Color from, Color to, double amount) => Color.FromRgb(
        (byte)(from.R + (to.R - from.R) * amount),
        (byte)(from.G + (to.G - from.G) * amount),
        (byte)(from.B + (to.B - from.B) * amount));

    private Brush SelectedTabBrush() => new LinearGradientBrush(
        ((SolidColorBrush)Resources["ThemeGlow"]).Color,
        ((SolidColorBrush)Resources["ThemeButton"]).Color, 14);

    private FrameworkElement View(string name) => (FrameworkElement)((DataTemplate)FindResource(name)).LoadContent();
    private static T At<T>(FrameworkElement view, string name) where T : FrameworkElement =>
        (T)(view.FindName(name) ?? throw new InvalidOperationException("Missing element: " + name));

    private static Button Bind(FrameworkElement view, string name, Action action)
    {
        var button = At<Button>(view, name);
        button.Click += (_, _) => action();
        return button;
    }

    private Border? weeklyPanel;
    private void Navigate(string destination)
    {
        if(weeklyPanel!=null){
            if(inlineTool.Content==weeklyPanel){inlineTool.Content=null;inlineTool.Visibility=Visibility.Collapsed;}
            page.Visibility=Visibility.Visible;weeklyPanel=null;
        }
        wordsList=null; wordsScroller=null; highlighted=-1;
        screen = destination;
        awakeButton = null;
        steamProgressLabel = null;
        steamPlayButton = null;
        clockLabel = detailLabel = timeLabel = statusLabel = trackLabel = artistLabel = focusLabel = weatherLabel = null;
        systemView = null;
        weatherPage = null;
        stopAlarmButton = null;
        weatherGlyph = temperatureLabel = activityTime = activityTitle = activityDetail = mediaPosition = mediaLength = null;
        like = shuffle = repeat = null;
        favoritesPanel = null;
        cover = playIcon = null;
        seek = null;
        wave = null;
        minutesBox = secondsBox = null;
        foreach (var item in navigation)
        {
            var selected = item.Name == screen;
            var hidden = item.Name != screen && settings.HiddenTabs.Contains(item.Name) &&
                item.Name is not ("Обзор" or "Параметры");
            item.Button.Visibility = hidden ? Visibility.Collapsed : Visibility.Visible;
            item.Button.Height = 43;
            item.Button.Margin = new Thickness(0, 2, 0, 2);
            item.Button.Content = TabLabel(item.Icon, item.Name, selected);
            item.Button.Background = selected
                ? SelectedTabBrush()
                : Brushes.Transparent;
            item.Button.SetResourceReference(Control.BorderBrushProperty,item.Name==screen?"ThemeAccent":"ThemeOutline");
        }
        var view = View(destination);
        ConfigurePage(view);
        if (destination == "Параметры") StudioSettings((StackPanel)view);
        page.Content = view;
        scroller.ScrollToTop();
        view.BeginAnimation(OpacityProperty, new DoubleAnimation(.25, 1, TimeSpan.FromMilliseconds(230)));
        Refresh();
    }

    private void Save()
    {
        if (verify) return;
        try { settings.Save(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { Announce("Не удалось сохранить данные"); }
    }

    private void Announce(string message)
    {
        banner = message;
        bannerUntil = DateTimeOffset.Now.AddSeconds(7);
        if (handlingVoice) SetAssistantStage(AssistantStage.Done, message);
        Refresh();
    }

    private void Refresh()
    {
        var now = DateTime.Now;
        var remaining = Remaining;
        var activeBanner = DateTimeOffset.Now < bannerUntil ? banner : "";
        var musicPriority = BrowserBridgeActive || playing || audibleMetadata || BrowserAudioOnly || DateTimeOffset.Now < keepMusicUntil && compactTrack.Length > 0;
        var steamStatus = SteamProgressText();
        UpdateTrim();
        shade.Visibility=!opened && winterMode ? Visibility.Visible:Visibility.Collapsed;
        var desiredWidth = alarmRinging ? 365 : musicPriority && timerSet ? 425 : activeBanner.Length > 0 || musicPriority || steamStatus is not null || Studio.Discord&&inCall || game!=null ? 365 : timerSet ? 310 : Small;
        if (musicPriority && !alarmRinging && (settings.AutoLyrics || verses.Count>0)) desiredWidth = timerSet ? 536 : 475;
        if (winterMode) desiredWidth += 38;
        if (compactWidth != desiredWidth)
        {
            compactWidth = desiredWidth;
            if(!IsLoaded && !opened)Width=desiredWidth;
            if (!opened && !transitioning && IsLoaded)
            {
                var from = Width;
                Width = desiredWidth;
                BeginAnimation(WidthProperty, new DoubleAnimation(from, desiredWidth, TimeSpan.FromMilliseconds(245))
                    { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
            }
        }
        brandName.Text = settings.Name;
        At<Image>(panel, "Brand").Source = AssistantAvatar() ?? ThemedIcon("aura");
        var displayArt = BrowserBridgeActive ? browserArtwork : BrowserAudioOnly ? null : audibleMetadata || playing && metadataSource == lastPlayingSource ? art : compactArt;
        compactBadge.Source = alarmRinging ? ThemedIcon("timer") : musicPriority ? displayArt ?? ThemedIcon("play") : wakePending ? ThemedIcon("mic") : AssistantAvatar() ?? ThemedIcon("aura");
        var face = At<AssistantEyes>(pill,"LittleEyes");
        var showFace = !musicPriority && !alarmRinging && settings.ShowEyes;
        face.Visibility = showFace ? Visibility.Visible : Visibility.Collapsed;
        compactBadge.Visibility = showFace ? Visibility.Collapsed : Visibility.Visible;
        compactWave.Active = musicPriority && !alarmRinging && (BrowserBridgeActive ? browserPlaying : playing || audibleMetadata || BrowserAudioOnly || DateTimeOffset.Now < keepMusicUntil);
        if(!compactWave.Active || opened || transitioning || !settings.PulseIsland) PulseIsland(0);
        compactWave.Visibility = compactWave.Active ? Visibility.Visible : Visibility.Collapsed;
        if (wave is not null) wave.Active = BrowserBridgeActive ? browserPlaying : playing || audibleMetadata || BrowserAudioOnly;
        compactTitle.Text = alarmRinging ? "Таймер · нажми, чтобы выключить звук" : musicPriority
            ? BrowserBridgeActive || playing || audibleMetadata || BrowserAudioOnly ? MediaTitle : compactTrack.Length > 0 ? compactTrack : "Музыка"
            : activeBanner.Length > 0 ? activeBanner : steamStatus ?? (game!=null ? GameLine23() : Studio.Discord && inCall ? callState : settings.Name);
        if (steamProgressLabel is not null) steamProgressLabel.Text = steamStatus ?? "";
        if (steamPlayButton is not null) steamPlayButton.Visibility = settings.TrackSteamDownloads && readySteamGame is not null
            ? Visibility.Visible : Visibility.Collapsed;
        compactInfo.Text = stayAwake ? "☕  " + now.ToString("HH:mm") : timerSet ? $"{now:HH:mm}   ·   {Format(remaining)}" : now.ToString("HH:mm");
        atmosphere.Set(winterMode ? Sky.Snow : weatherSky,
            winterMode || opened && screen=="Обзор" && settings.PerformanceProfile == 0, settings.PerformanceProfile != 0);
        Panel.SetZIndex(atmosphere, winterMode ? 1 : 0);
        SyncSong(musicPriority && !alarmRinging);
        UpdatePet();
        UpdateDockClock();
        if (weatherLabel is not null) weatherLabel.Text = weather.Length == 0 ? "Задай город в параметрах" : weather;
        if (temperatureLabel is not null) temperatureLabel.Text = weatherTemperature;
        if (weatherGlyph is not null)
            weatherGlyph.Text = weatherSky == Sky.Neutral ? "" : WeatherGlyph(weatherSky);
        if (activityTime is not null)
        {
            var total = TimeSpan.FromSeconds(System.Linq.Enumerable.Sum(settings.Today.Apps.Values));
            activityTitle!.Text = focus.IsRunning ? "Сеанс фокуса" : "Сегодня за компьютером";
            activityDetail!.Text = timerSet ? "Таймер" : focus.IsRunning ? "Подсчёт активных приложений" : "Активное время";
            activityTime.Text = timerSet ? Format(remaining) : Format(focus.IsRunning ? focus.Elapsed : total);
        }
        var length = BrowserBridgeActive && browserDuration > TimeSpan.Zero ? browserDuration : trackLength;
        var position = BrowserBridgeActive && browserDuration > TimeSpan.Zero ? browserPosition : trackPosition;
        if (mediaPosition is not null) mediaPosition.Text = length > TimeSpan.Zero ? Format(position) : "—:—";
        if (mediaLength is not null) mediaLength.Text = length > TimeSpan.Zero ? Format(length) : "—:—";
        if (clockLabel is not null) clockLabel.Text = now.ToString("HH:mm");
        if (detailLabel is not null) detailLabel.Text = now.ToString("dddd, d MMMM", CultureInfo.GetCultureInfo("ru-RU"));
        if (timeLabel is not null) timeLabel.Text = alarmRinging && !showStopwatch ? "00:00" :
            showStopwatch ? WatchTime(stopwatch.Elapsed) : Format(remaining);
        if(screen=="Время" && page.Content is FrameworkElement tv)
            At<StackPanel>(tv,"Duration").IsEnabled=!timerSet;
        if (stopAlarmButton is not null) stopAlarmButton.Visibility = alarmRinging ? Visibility.Visible : Visibility.Collapsed;
        if (focusLabel is not null) focusLabel.Text = Format(focus.Elapsed);
        if (statusLabel is not null) statusLabel.Text = activeBanner;
        if (micText is not null) micText.Text = voiceStarting ? "Подключение…" :
            voice is null ? "Микрофон выкл." : wakePending ? "Жду команду" : "Слушаю";
        if (micButton is not null) micButton.IsEnabled = !voiceStarting;
        RefreshMusicButtons();
        if (trackLabel is not null) trackLabel.Text = MediaTitle;
        if (artistLabel is not null) artistLabel.Text = MediaSubtitle;
        if (cover is not null) cover.Source = BrowserBridgeActive ? browserArtwork : BrowserAudioOnly ? null : art;
        if (playIcon is not null) playIcon.Source = ThemedIcon((BrowserBridgeActive ? browserPlaying : playing) ? "pause" : "play", onAccent: true);
        if (seek is not null)
        {
            seek.IsEnabled = BrowserControlsAvailable ? length > TimeSpan.Zero : canSeek && !BrowserAudioOnly;
            if (!seek.IsMouseCaptureWithin && !seek.IsKeyboardFocusWithin)
            {
                seek.Maximum = Math.Max(1, length.TotalSeconds);
                seek.Value = Math.Clamp(position.TotalSeconds, 0, seek.Maximum);
            }
        }
    }

    private static string Format(TimeSpan value) => value.TotalHours >= 1 ?
        $"{(int)value.TotalHours:00}:{value.Minutes:00}:{value.Seconds:00}" :
        $"{(int)value.TotalMinutes:00}:{value.Seconds:00}";

    private TimeSpan Remaining => timerSet
        ? TimeSpan.FromSeconds(Math.Max(0, Math.Ceiling((timerLength - timer.Elapsed).TotalSeconds)))
        : timerLength;
}



















