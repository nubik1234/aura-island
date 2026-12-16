using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Aura;

internal sealed partial class Island
{
    private void ConfigurePage(FrameworkElement view)
    {
        statusLabel = view.FindName("Status") as TextBlock;
        switch (screen)
        {
            case "Обзор": ConfigureOverview(view); break;
            case "Система": ConfigureSystem(view); break;
            case "Погода": ConfigureWeatherPage(view); break;
            case "Снимки":
                Bind(view, "Capture", () => _ = Screenshot()).Content = IconLabel("camera", "Весь экран", out var captureLabel);
                captureLabel.Foreground = Paint("#281636");
                Bind(view, "Files", OpenScreenshots).Content = IconLabel("folder", "Открыть папку", out _);
                Bind(view, "Snip", Snip);
                Bind(view, "EditScreenshot", EditScreenshot);
                Bind(view, "RecordScreen", () =>
                {
                    try { Desktop.Open("ms-screenclip://capture/video?user-agent=Aura"); }
                    catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
                    { Announce("Запись недоступна в установленной версии «Ножниц»."); }
                });
                Bind(view, "TransferFiles", () => _ = ShowPhoneTransfer());
                Bind(view, "ScreenText", async () => ShowTextTool("Текст с экрана", await ReadScreenText()));
                break;
            case "Время": ConfigureTimer(view); break;
            case "Фокус": ConfigureFocus(view); break;
            case "Итоги": Bind(view, "WeekReport", ShowWeeklyReport); ConfigureReport(view, false); break;
            case "Запуск": ConfigureLauncher(view); break;
            case "Заметки": ConfigureNotes(view); break;
            case "Параметры": ConfigureSettings(view); break;
        }
    }

    private void ConfigureOverview(FrameworkElement view)
    {
        if(Studio.Deck)DeckDefaults();
        ConfigureOverviewUpdate(view);
        var call=Bind(view,"Call2",VoiceButton23);
        if(Studio.Discord){call.Visibility=Visibility.Visible;call.Content=Glass23(Txt23("Discord   ·   Проверяю подключение…"),0,11);}
        if(Studio.Deck)At<ContentControl>(view,"Deck2").Content=Studio.Keys.Count>0?Tiles():Caption2("Назначь действия в Параметрах → Stream Deck");
        Bind(view,"SongWords",ToggleSongPanel);
        SetupSongPanel(view);
        steamProgressLabel = At<TextBlock>(view, "SteamProgress");
        steamPlayButton = Bind(view, "SteamPlay", PlayCompletedSteamGame);
        Bind(view, "QuickSearch", ShowActionSearch);
        Bind(view, "DashboardWidget", ShowDesktopWidget);
        Bind(view, "DashboardKeys", ShowKeysWidget);
        awakeButton = Bind(view, "StayAwake", () => SetAwake(!stayAwake));
        awakeButton.Content = stayAwake ? "Разрешить сон" : "Не спать";
        clockLabel = At<TextBlock>(view, "Clock");
        detailLabel = At<TextBlock>(view, "Date");
        weatherLabel = At<TextBlock>(view, "Weather");
        weatherGlyph = At<TextBlock>(view, "WeatherGlyph");
        temperatureLabel = At<TextBlock>(view, "Temperature");
        activityTitle = At<TextBlock>(view, "ActivityTitle");
        activityDetail = At<TextBlock>(view, "ActivityDetail");
        activityTime = At<TextBlock>(view, "ActivityTime");
        mediaPosition = At<TextBlock>(view, "Position");
        mediaLength = At<TextBlock>(view, "Length");
        At<System.Windows.Controls.Image>(view, "ActivityIcon").Source = ThemedIcon("report");
        trackLabel = At<TextBlock>(view, "Track");
        artistLabel = At<TextBlock>(view, "Artist");
        wave = At<MusicWave>(view, "Wave");
        cover = At<System.Windows.Controls.Image>(view, "Cover");
        cover.Clip = new RectangleGeometry(new Rect(0, 0, cover.Width, cover.Height), 14, 14);
        At<System.Windows.Controls.Image>(view, "MusicIcon").Source = ThemedIcon("play");
        seek = At<Slider>(view, "Seek");
        var slider = seek;
        slider.AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler((_, _) => _ = Seek(slider.Value)), true);
        async void ChangeMusicVolume(int amount)
        {
            try { Announce(await AdjustVolume(amount)); }
            catch (Exception) { Announce("Не удалось изменить громкость музыки"); }
        }
        Bind(view, "VolumeDown", () => ChangeMusicVolume(-10)).Content = AssetIcon("volume-down");
        Bind(view, "VolumeUp", () => ChangeMusicVolume(10)).Content = AssetIcon("volume-up");
        At<Button>(view, "Favorites").Content = AssetIcon("favorites");
        Bind(view, "Previous", () => _ = MediaControl("previous")).Content = AssetIcon("previous");
        Bind(view, "Next", () => _ = MediaControl("next")).Content = AssetIcon("next");
        playIcon = AssetIcon("play");
        Bind(view, "Play", () => _ = MediaControl("toggle")).Content = playIcon;
        SetupMusicOptions(view);
    }

    private void ConfigureTimer(FrameworkElement view)
    {
        timeLabel = At<TextBlock>(view, "Time");
        minutesBox = At<TextBox>(view, "Minutes");
        secondsBox = At<TextBox>(view, "Seconds");
        minutesBox.Text = ((int)timerLength.TotalMinutes).ToString();
        secondsBox.Text = timerLength.Seconds.ToString();
        At<StackPanel>(view, "Duration").Visibility = showStopwatch ? Visibility.Collapsed : Visibility.Visible;
        var timerTab = Bind(view, "TimerTab", () => { showStopwatch = false; Navigate("Время"); });
        var watchTab = Bind(view, "WatchTab", () => { showStopwatch = true; Navigate("Время"); });
        var activeTab = showStopwatch ? watchTab : timerTab;
        activeTab.SetResourceReference(Control.BackgroundProperty, "ThemeAccent");
        activeTab.SetResourceReference(Control.ForegroundProperty, "ThemeInkDark");
        Bind(view, "Start", TimerStart);
        stopAlarmButton = Bind(view, "StopAlarm", StopTimerAlarm);
        ConfigureAlarmSound(view);
        ConfigureDial(view);
        Bind(view, "Pause", () =>
        {
            if (showStopwatch) stopwatch.Stop();
            else if (alarmRinging) StopTimerAlarm();
            else timer.Stop();
            Refresh();
        });
        Bind(view, "Reset", () =>
        {
            if (showStopwatch) {stopwatch.Reset(); laps.Clear(); At<StackPanel>(view,"Laps").Children.Clear();}
            else { StopTimerAlarm(); pomodoro = false; timer.Reset(); timerSet = false; }
            Refresh();
        });

    }

    private void ConfigureFocus(FrameworkElement view)
    {
        focusLabel = At<TextBlock>(view, "Elapsed");
        At<TextBlock>(view, "Description").Text = focus.IsRunning ?
            "Аура считает активное время по приложениям." : "Запусти сеанс, чтобы увидеть, на что ушло время.";
        Bind(view, "Toggle", ToggleFocus).Content = focus.IsRunning ? "Завершить сеанс" : "Начать сеанс";
        Bind(view, "Notifications", OpenNotificationSettings);
        At<ContentControl>(view, "Report").Visibility = !focus.IsRunning && focus.Elapsed > TimeSpan.Zero ?
            Visibility.Visible : Visibility.Collapsed;
        if (!focus.IsRunning && focus.Elapsed > TimeSpan.Zero) ConfigureReport(view, true);
    }

    private void ConfigureReport(FrameworkElement view, bool session)
    {
        var report = View("Report");
        At<ContentControl>(view, "Report").Content = report;
        At<TextBlock>(report, "ReportTitle").Text = session ? "Активное время сеанса" : "Активное время сегодня";
        At<TextBlock>(report, "Total").Text = "—";
        var begin = At<Button>(report, "Begin");
        var showingAll = false;
        Bind(report, "Details", () =>
        {
            showingAll = !showingAll;
            PresentReport(report, session, showingAll);
        });
        begin.Click += (_, _) =>
        {
            PresentReport(report, session);
            showingAll = false;
            if (session)
                scroller.ScrollToVerticalOffset(report.TranslatePoint(new Point(0, 0), view).Y);
        };
    }

    private void PresentReport(FrameworkElement report, bool session, bool all = false)
    {
        var day = settings.Today;
        var apps = session ? focusApps : day.Apps;
        var total = apps.Values.Sum();
        var visible = apps.OrderByDescending(entry => entry.Value).ThenBy(entry => entry.Key).ToArray();
        var rows = At<ItemsControl>(report, "Rows");
        rows.ItemsSource = null;
        rows.ItemsSource = (session || all ? visible : visible.Take(3)).Select(entry => new ReportEntry(FriendlyName(entry.Key),
            Format(TimeSpan.FromSeconds(entry.Value)), ResolveAppIcon(entry.Key),
            (double)entry.Value / Math.Max(1, total))).ToArray();
        At<TextBlock>(report, "Total").Text = Format(TimeSpan.FromSeconds(total));
        At<TextBlock>(report, "Foot").Text = total == 0 ? "Пока нет данных об активных приложениях." : "";
        var details = At<Button>(report, "Details");
        details.Visibility = session ? Visibility.Collapsed : Visibility.Visible;
        details.Content = all ? "Свернуть" : "Подробнее";
        At<System.Windows.Controls.Primitives.UniformGrid>(report, "Metrics").Visibility =
            session || all ? Visibility.Collapsed : Visibility.Visible;
        if (!session)
        {
            var top = day.TrackPlays.OrderByDescending(item => item.Value)
                .ThenBy(item => item.Key, StringComparer.CurrentCultureIgnoreCase).FirstOrDefault();
            At<TextBlock>(report, "TrackCount").Text = day.Tracks.ToString();
            var topTrack = At<TextBlock>(report, "TopTrack");
            topTrack.Text = top.Key is null ? "—" : $"{top.Key} · {top.Value}×";
            topTrack.ToolTip = topTrack.Text;
            At<TextBlock>(report, "Screenshots").Text = day.Screenshots.ToString();
            At<TextBlock>(report, "FocusMetric").Text = Format(TimeSpan.FromSeconds(day.FocusSeconds));
        }
        At<Button>(report, "Begin").Content = "Повторить";
        Arrive23(At<TextBlock>(report,"Total"));
        var cards=At<System.Windows.Controls.Primitives.UniformGrid>(report,"Metrics");
        for(int i=0;i<cards.Children.Count;i++){
            var tile=(Border)cards.Children[i];
            tile.Background=Glass23(new Grid(),i).Background;
            var content=(StackPanel)tile.Child;
            ((TextBlock)content.Children[0]).Foreground=Paint23("ink");
            ((TextBlock)content.Children[1]).Foreground=Paint23(Hues23[i]);
            Arrive23(tile,90*i+130);
        }
    }

    private string FriendlyName(string app)
    {
        if (settings.AppNames.TryGetValue(app, out var name)) return name;
        return app switch
        {
            "explorer" => "Проводник", "msedge" => "Microsoft Edge", "chrome" => "Google Chrome",
            "notepad" => "Блокнот", "WindowsTerminal" => "Терминал Windows", "Code" => "Visual Studio Code",
            _ => app
        };
    }

    private ImageSource? ResolveAppIcon(string app)
    {
        if (!appIcons.TryGetValue(app, out var image) && settings.AppPaths.TryGetValue(app, out var path))
            appIcons[app] = image = ReadIcon(path);
        return image ?? ThemedIcon("apps");
    }

    private static BitmapSource? ReadIcon(string path)
    {
        if (!Path.IsPathFullyQualified(path))
        {
            path = Path.Combine(Environment.SystemDirectory, path);
        }
        if (!File.Exists(path)) return null;
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon is null) return null;
            var image = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(32, 32));
            image.Freeze();
            return image;
        }
        catch (Exception error) when (error is ArgumentException or IOException or System.ComponentModel.Win32Exception)
        { return null; }
    }

    private void ConfigureLauncher(FrameworkElement view)
    {
        var name = At<TextBox>(view, "ShortcutName");
        var group = At<TextBox>(view, "Group");
        ConfigureSiteShortcut(view, name, group);
        At<ItemsControl>(view, "Groups").ItemsSource = settings.Shortcuts.GroupBy(link => link.Group)
            .Select(section => new ShortcutSection(section.Key, section.Select(item =>
                new ShortcutItem(item.Name, item.Path, ReadIcon(item.Path) ?? ThemedIcon("apps"),
                    new ClickCommand(() => Launch(item)), new ClickCommand(() => EditShortcut(item)),
                    new ClickCommand(() => RemoveShortcut(item)))).ToArray()))
            .ToArray();
        Bind(view, "AddInstalled", () => _ = AddInstalledShortcut(name.Text, group.Text));
        Bind(view, "Add", () =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Все файлы (*.*)|*.*" };
            if (dialog.ShowDialog(this) != true) return;
            var title = name.Text.Trim();
            if (title.Length == 0) title = Path.GetFileNameWithoutExtension(dialog.FileName);
            if (settings.Shortcuts.Any(item => Voice.Normalize(item.Name) == Voice.Normalize(title)))
            { Announce("Ярлык с таким именем уже есть"); return; }
            settings.Shortcuts.Add(new Shortcut(title, dialog.FileName,
                group.Text.Trim().Length == 0 ? "Мои программы" : group.Text.Trim()));
            Save();
            Navigate("Запуск");
        });
    }

    private void ConfigureSettings(FrameworkElement view)
    {
        var name = At<TextBox>(view, "Name");
        name.Text = settings.Name;
        At<TextBlock>(view, "Example").Text = $"«{settings.Name}, поставь таймер на пять минут»";
        Bind(view, "SaveName", () => ApplyName(name.Text));
        name.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Enter) return;
            ApplyName(name.Text);
            args.Handled = true;
        };
        var fullscreen = At<CheckBox>(view, "Fullscreen");
        fullscreen.IsChecked = settings.HideFullscreen;
        fullscreen.Click += (_, _) => { settings.HideFullscreen = fullscreen.IsChecked == true; Save(); };
        var notifications = At<CheckBox>(view, "Notifications");
        notifications.IsChecked = settings.ReadNotifications;
        notifications.Click += async (_, _) =>
        {
            settings.ReadNotifications = notifications.IsChecked == true;
            if (settings.ReadNotifications && !await ReadNotifications(true)) settings.ReadNotifications = false;
            if (!settings.ReadNotifications) StopNotifications();
            notifications.IsChecked = settings.ReadNotifications;
            Save();
        };
        var transparency = At<Slider>(view, "Transparency");
        transparency.Value = settings.Transparency;
        var opacityLabel = At<TextBlock>(view, "OpacityValue");
        opacityLabel.Text = $"{transparency.Value:P0}";
        transparency.ValueChanged += (_, _) =>
        {
            settings.Transparency = transparency.Value;
            opacityLabel.Text = $"{transparency.Value:P0}";
            ApplyGlassOpacity();
        };
        transparency.LostMouseCapture += (_, _) => Save();
        transparency.LostKeyboardFocus += (_, _) => Save();
        Bind(view, "Theme0", () => SetTheme(0));
        Bind(view, "Theme1", () => SetTheme(1));
        Bind(view, "Theme2", () => SetTheme(2));
        Bind(view, "Theme3", () => SetTheme(3));
        Bind(view, "Theme4", () => SetTheme(4));
        Bind(view, "Theme5", () => SetTheme(5));
        Bind(view, "Theme6", () => SetTheme(6));
        var palette = At<WrapPanel>(view, "ThemePalette");
        foreach (var (index, label, tint) in new[]
        {
            (7, "Коралл", "#EA7A77"), (8, "Лагуна", "#57D4D0"), (9, "Черника", "#9177EA"),
            (10, "Янтарь", "#E39A56"), (11, "Лёд", "#9ACBDC")
        })
        {
            var choice = new Button { Content = label, Background = Paint(tint), Foreground = Paint("#17171C"),
                Margin = new Thickness(0, 4, 7, 0) };
            choice.Click += (_, _) => SetTheme(index);
            palette.Children.Add(choice);
        }
        var design = At<ComboBox>(view, "SurfaceDesign");
        design.ItemsSource = new[] { "Матовое стекло", "Сияние", "Ночная панель" };
        design.SelectedIndex = Math.Clamp(settings.SurfaceDesign, 0, 2);
        design.SelectionChanged += (_, _) =>
        {
            settings.SurfaceDesign = Math.Max(0, design.SelectedIndex);
            ApplyTheme();
            Save();
        };
        Bind(view, "Background", PickWallpaper);
        Bind(view, "Clear", () => { settings.Wallpaper = ""; ApplyTheme(); Save(); });
        var city = At<TextBox>(view, "City");
        city.Text = settings.City;
        Bind(view, "WeatherCity", () => { settings.City = city.Text.Trim(); RememberWeatherCity(settings.City); Save(); _ = RefreshWeather(settings.City); });
        ConfigureSettingsExtras(view);
    }

    private void ApplyName(string input)
    {
        var name = input.Trim();
        if (Voice.Normalize(name).Length < 2 || name.Length > 48)
        { Announce("Введи имя длиной от 2 до 48 символов"); return; }
        settings.Name = name;
        wakePending = false;
        if (tray is not null) tray.Text = name;
        Save();
        Navigate("Параметры");
        Announce($"Имя помощника: {name}");
    }

    private void SetTheme(int theme) { settings.Theme = theme; ApplyTheme(); Save(); }

    private void PickWallpaper()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Картинки (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg" };
        if (dialog.ShowDialog(this) != true) return;
        settings.Wallpaper = dialog.FileName;
        ApplyTheme();
        Save();
    }

    private void OpenNotificationSettings()
    {
        try { Desktop.Open("ms-settings:notifications"); }
        catch (Exception) { Announce("Настройки уведомлений не открылись"); }
    }

    private sealed record ShortcutSection(string Name, ShortcutItem[] Entries);
    private sealed record ShortcutItem(string Name, string Path, ImageSource? Icon, ICommand Command, ICommand Edit, ICommand Remove);
    private sealed class ClickCommand(Action action) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => action();
    }
}












