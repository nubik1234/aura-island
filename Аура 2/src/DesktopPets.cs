using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Aura;

internal sealed partial class Island
{
    private static readonly string[] DesktopPets = { "Без питомца", "Тенёк · чёрный кот", "Персик · рыжий кот",
        "Снежка · белая кошка", "Плюш · корги" };
    private readonly CroppedBitmap?[] petImages = new CroppedBitmap?[4];
    private Window? petWindow;
    private Image? petImage;
    private TextBlock? petMood;
    private TranslateTransform? petMotion, petLook;
    private RotateTransform? petTilt;
    private readonly CroppedBitmap?[] kittenPoses = new CroppedBitmap?[4];
    private readonly DispatcherTimer petTimer = new() { Interval = TimeSpan.FromMilliseconds(125) };
    private DateTimeOffset petPlayUntil;
    private int shownPose = -1;
    private string lastPetMood = "";
    private int shownPet;
    private int shownPetProfile = -1;

    private void ConfigureDesktopTools(StackPanel panel)
    {
        panel.Children.Add(new TextBlock { Text = "Рабочий стол", FontSize = 17, Margin = new Thickness(0, 10, 0, 4) });
        var pet = new ComboBox { ItemsSource = DesktopPets, SelectedIndex = Math.Clamp(settings.Pet, 0, DesktopPets.Length - 1) };
        var placement = new ComboBox { ItemsSource = new[] { "Питомец сбоку", "Питомец снизу" }, SelectedIndex = settings.PetBelow ? 1 : 0 };
        pet.Visibility=Visibility.Collapsed;pet.IsEnabled = placement.IsEnabled = false;
        pet.ItemsSource = new[] { "Питомцы · скоро" };
        pet.SelectedIndex = 0;
        placement.Visibility = Visibility.Collapsed;
        var monitor = new ComboBox { ToolTip = "Монитор островка" };
        var screens = System.Windows.Forms.Screen.AllScreens;
        monitor.Items.Add("Основной монитор");
        foreach (var screenInfo in screens) monitor.Items.Add(screenInfo.DeviceName);
        monitor.SelectedIndex = Math.Max(0, monitor.Items.IndexOf(settings.IslandMonitor));
        var quality = new ComboBox { ItemsSource = new[] { "Красота", "Баланс", "Экономия" },
            SelectedIndex = Math.Clamp(settings.PerformanceProfile, 0, 2), ToolTip = "Плавность и эффекты" };
        foreach (var item in new[] { pet, placement, monitor, quality }) panel.Children.Add(item);
        void Option(string title, bool value, Action<bool> save)
        {
            var option = new CheckBox { Content = title, IsChecked = value };
            option.Click += (_, _) => { save(option.IsChecked == true); Save(); Refresh(); };
            panel.Children.Add(option);
        }
        Option("Часы при простое", settings.IdleClock, value => settings.IdleClock = value);
        
        Option("Прятать островок в браузерах", settings.HideInBrowsers, value => settings.HideInBrowsers = value);
        var steam = new CheckBox { Content = "Показывать загрузки Steam", IsChecked = settings.TrackSteamDownloads };
        steam.Click += (_, _) => { settings.TrackSteamDownloads = steam.IsChecked == true; Save(); Refresh(); };
        panel.Children.Add(steam);
        var widgets = new WrapPanel();
        var desktop = new Button { Content = "Виджет рабочего стола" };
        var keys = new Button { Content = "Подсветка WASD" };
        desktop.Click += (_, _) => ShowDesktopWidget();
        keys.Click += (_, _) => ShowKeysWidget();
        widgets.Children.Add(desktop);
        widgets.Children.Add(keys);
        var wallpaper = new Button { Content = "Обои рабочего стола" };
        wallpaper.Click += (_, _) => PickDesktopWallpaper();
        widgets.Children.Add(wallpaper);
        panel.Children.Add(widgets);
        pet.SelectionChanged += (_, _) => { settings.Pet = Math.Max(0, pet.SelectedIndex); Save(); UpdatePet(); };
        placement.SelectionChanged += (_, _) => { settings.PetBelow = placement.SelectedIndex == 1; Save(); PositionPet(); };
        monitor.SelectionChanged += (_, _) =>
        {
            settings.IslandMonitor = monitor.SelectedIndex > 0 ? (string)monitor.SelectedItem : "";
            Save();
            Position();
        };
        quality.SelectionChanged += (_, _) => { settings.PerformanceProfile = quality.SelectedIndex; Save(); Refresh(); };
    }

    private Rect IslandWorkArea()
    {




        var monitor = System.Windows.Forms.Screen.AllScreens.FirstOrDefault(item => item.DeviceName == settings.IslandMonitor);
        var source = PresentationSource.FromVisual(this)?.CompositionTarget;
        if (monitor is null || source is null) return SystemParameters.WorkArea;
        var area = monitor.WorkingArea;
        var transform = source.TransformFromDevice;
        var topLeft = transform.Transform(new Point(area.Left, area.Top));
        var bottomRight = transform.Transform(new Point(area.Right, area.Bottom));
        return new Rect(topLeft, bottomRight);
    }

    private static bool PetsAvailable => false;
    private void UpdatePet()
    {
        if (!PetsAvailable || closing || !IsVisible || settings.Pet is < 1 or > 4)
        {
            petTimer.Stop();
            petWindow?.Hide();
            return;
        }
        if (Art("desktop-pets") is not BitmapSource atlas) return;
        if (petWindow is null)
        {
            petMotion = new TranslateTransform();
            petLook = new TranslateTransform();
            petTilt = new RotateTransform();
            var transform = new TransformGroup();
            transform.Children.Add(petTilt);
            transform.Children.Add(petMotion);
            transform.Children.Add(petLook);
            petImage = new Image { Width = 96, Height = 94, RenderTransform = transform,
                RenderTransformOrigin = new Point(.5, .82), VerticalAlignment = VerticalAlignment.Bottom };
            petMood = new TextBlock { FontSize = 13, HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top, Foreground = Brushes.White };
            var content = new Grid();
            content.Children.Add(petImage);
            content.Children.Add(petMood);
            petWindow = new Window
            {
                Owner = this, ShowInTaskbar = false, ShowActivated = false, Topmost = true,
                AllowsTransparency = true, Background = Brushes.Transparent, WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize, Focusable = false, Width = 112, Height = 108, Content = content
            };
            petWindow.SourceInitialized += (_, _) =>
            {
                var handle = new WindowInteropHelper(petWindow).Handle;
                SetWindowLong(handle, -20, GetWindowLong(handle, -20) | 0x08000000);
            };
            petImage.Cursor = System.Windows.Input.Cursors.Hand;
            petImage.ToolTip = "Поиграть с питомцем";
            petImage.MouseLeftButtonUp += (_, _) =>
            {
                petPlayUntil = DateTimeOffset.Now.AddSeconds(3);
                AnimatePet();
            };
            petTimer.Tick += (_, _) => AnimatePet();
        }
        var index = settings.Pet - 1;
        if (shownPet != settings.Pet)
        {
            var width = atlas.PixelWidth / 2;
            var height = atlas.PixelHeight / 2;
            var image = petImages[index] ??= new CroppedBitmap(atlas, new Int32Rect(
                index % 2 * width, index / 2 * height, width, height));
            petImage!.Source = image;
            shownPet = settings.Pet;
            shownPose = -1;
        }
        PositionPet();
        if (!petWindow.IsVisible && !verify) petWindow.Show();
        if (!verify && !petTimer.IsEnabled) petTimer.Start();
        AnimatePet();
    }

    private void AnimatePet()
    {
        if (petWindow is null || petImage is null || closing) return;
        var near = false;
        var direction = 0d;
        if (petWindow.IsVisible && !verify)
        {
            var mouse = System.Windows.Forms.Cursor.Position;
            var point = petWindow.PointFromScreen(new Point(mouse.X, mouse.Y));
            direction = Math.Clamp((point.X - petWindow.Width / 2) / 135, -1, 1);
            near = point.X >= -70 && point.X <= petWindow.Width + 70 && point.Y >= -50 && point.Y <= petWindow.Height + 65;
        }
        var playingWithPet = DateTimeOffset.Now < petPlayUntil;
        var mood = alarmRinging ? "!" : playingWithPet ? "♥" :
            playing || browserPlaying && BrowserBridgeActive ? "♪" : near || textToolBusy ? "✦" :
            Desktop.Idle() ? "Zz" : "";
        var pose = mood switch { "♥" or "♪" or "!" => 2, "✦" => 1, "Zz" => 3, _ => 0 };
        if (settings.Pet == 1 && pose != shownPose && Art("curious-kitten") is BitmapSource sheet)
        {
            var region = pose switch
            {
                1 => new Int32Rect(628, 0, 626, 590),
                2 => new Int32Rect(0, 595, 610, 659),
                3 => new Int32Rect(610, 625, 644, 629),
                _ => new Int32Rect(0, 0, 620, 590)
            };
            petImage.Source = kittenPoses[pose] ??= new CroppedBitmap(sheet, region);
            shownPose = pose;
        }
        if (petLook is not null && petTilt is not null)
        {
            var interactive = settings.PerformanceProfile != 2 && mood != "Zz";
            var target = interactive ? direction * (near ? 10 : 4) : 0;
            petLook.X += (target - petLook.X) * .55;
            petTilt.Angle += ((interactive ? direction * 8 : 0) - petTilt.Angle) * .55;
        }
        if (lastPetMood != mood || shownPetProfile != settings.PerformanceProfile)
        {
            lastPetMood = mood;
            shownPetProfile = settings.PerformanceProfile;
            petMood!.Text = mood;
            var height = settings.PerformanceProfile == 2 ? 0 : mood switch { "!" or "♥" => -13, "♪" => -8, "✦" => -5, "Zz" => -2, _ => -3 };
            petMotion!.BeginAnimation(TranslateTransform.YProperty, height == 0 ? null : new DoubleAnimation(0, height,
                TimeSpan.FromMilliseconds(mood == "Zz" ? 1500 : 680)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
        }
    }

    private void PositionPet()
    {
        if (petWindow is null) return;
        var area = IslandWorkArea();
        var rightSpace = area.Right - (Left + ActualWidth);
        var leftSpace = Left - area.Left;
        var below = settings.PetBelow || Math.Max(rightSpace, leftSpace) < petWindow.Width + 4;
        var left = below ? Left + (ActualWidth - petWindow.Width) / 2 :
            rightSpace >= petWindow.Width + 4 ? Left + ActualWidth + 4 : Left - petWindow.Width - 4;
        var top = below ? Top + ActualHeight + 3 : Top;
        petWindow.Left = Math.Clamp(left, area.Left, Math.Max(area.Left, area.Right - petWindow.Width));
        petWindow.Top = Math.Clamp(top, area.Top, Math.Max(area.Top, area.Bottom - petWindow.Height));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr window, int index);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr window, int index, int value);
}
