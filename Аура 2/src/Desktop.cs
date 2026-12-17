using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms;

namespace Aura;

internal sealed record Shortcut(string Name, string Path, string Group,
    BrowserChoice Browser = BrowserChoice.Default, bool PlayOnSite = false);
internal enum BrowserChoice { Default, Yandex, Chrome, Edge, Firefox }
internal sealed record StartupRule(Guid Id, string ShortcutName, string Process, bool Enabled = true);
internal sealed class JournalNote
{
    public string Rich {get;set;}="";
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public DateTimeOffset Updated { get; set; } = DateTimeOffset.Now;
    public override string ToString() => string.IsNullOrWhiteSpace(Title) ? "Без названия" : Title;
}
internal sealed class Todo
{
    public DateTimeOffset? Deadline { get; set; }
    public string Text { get; set; } = "";
    public bool Done { get; set; }
}
internal sealed record FavoriteTrack(string Key, string Title, string Artist);
internal enum ReminderMode { Once, Daily, Application }
internal sealed record Reminder(string Text, DateTimeOffset Due, ReminderMode Mode = ReminderMode.Once,
    string Process = "", DateOnly? LastDay = null, int? DailyMinute = null);
internal sealed class Day
{
    public Dictionary<string, int> Apps { get; set; } = new();
    public int Tracks { get; set; }
    public Dictionary<string, int> TrackPlays { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public int Screenshots { get; set; }
    public int Timers { get; set; }
    public int FocusSeconds { get; set; }
}

internal sealed class Preferences
{
    public string AnswerModelFolder { get; set; } = "";
    public string Name { get; set; } = "";
    public bool? WinterMode { get; set; }
    public bool PulseIsland { get; set; } = true;
    public bool ShowEyes { get; set; } = true;
    public bool AutoLyrics { get; set; }
    public bool FestiveDecorations { get; set; }
    public bool IdleClock { get; set; }
    public bool HideInBrowsers { get; set; }
    public bool TrackSteamDownloads { get; set; }
    public StudioPrefs Extras {get;set;}=new();
    public bool StudioReady { get; set; }
    public int Pet { get; set; }
    public bool PetBelow { get; set; }
    public bool PinDesktopWidget { get; set; }
    public bool PinKeysWidget { get; set; }
    public int PerformanceProfile { get; set; }
    public string IslandMonitor { get; set; } = "";
    public bool WebSearch { get; set; } = true;
    public bool AutoSearch { get; set; }
    public string AssistantAvatar { get; set; } = "";
    public List<string> HiddenTabs { get; set; } = new();
    public List<AssistantMode> AssistantModes { get; set; } = new();
    public string Note { get; set; } = "";
    public List<JournalNote> Notes { get; set; } = new();
    public List<Todo> Todos { get; set; } = new();
    public bool LegacyNoteImported { get; set; }

    public void ImportLegacyNote()
    {
        if (LegacyNoteImported) return;
        LegacyNoteImported = true;
        if (!string.IsNullOrWhiteSpace(Note))
            Notes.Insert(0, new JournalNote { Title = "Прежняя заметка", Text = Note });
    }
    public List<FavoriteTrack> Favorites { get; set; } = new();
    public List<StartupRule> StartupRules { get; set; } = new();
    public bool Listen { get; set; }
    public bool HideFullscreen { get; set; } = true;
    public uint HotkeyModifiers { get; set; } = 3;
    public uint HotkeyKey { get; set; } = 0x48;
    public bool ReminderNotifications { get; set; } = true;
    public int ReminderVolume { get; set; } = 70;
    public int ReminderTone { get; set; }
    public string ReminderSoundPath { get; set; } = "";
    public bool ReadNotifications { get; set; }
    public int SurfaceDesign { get; set; }
    public int Theme { get; set; }
    public double Transparency { get; set; } = 1;
    public string City { get; set; } = "";
    public List<string> WeatherCities { get; set; } = new();
    public int TimerVolume { get; set; } = 100;
    public string TimerSoundPath { get; set; } = "";
    public string Wallpaper { get; set; } = "";
    public List<Reminder> Reminders { get; set; } = new();
    public List<Shortcut> Shortcuts { get; set; } = new()
    {
        new("Калькулятор", "calc.exe", "Windows"),
        new("Блокнот", "notepad.exe", "Windows"),
        new("Проводник", "explorer.exe", "Windows")
    };
    public Dictionary<string, Day> Days { get; set; } = new();
    public Dictionary<string, string> AppPaths { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> AppNames { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Day Today
    {
        get
        {
            var key = DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            if (!Days.TryGetValue(key, out var day)) Days[key] = day = new Day();
            return day;
        }
    }

    public static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AuraIsland2");
    private static readonly string FileName = Path.Combine(Folder, "preferences.json");

    public static Preferences Load()
    {
        try
        {
            var old = Path.Combine(Path.GetDirectoryName(Folder)!, "AuraIsland", "preferences.json");
            if (!File.Exists(FileName) && File.Exists(old))
                return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(old)) ?? new();
            if (File.Exists(FileName))
                return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(FileName)) ?? new();
        }
        catch (IOException) { }
        catch (JsonException) { }
        return new();
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FileName + ".tmp", JsonSerializer.Serialize(this));
        File.Move(FileName + ".tmp", FileName, true);
    }
}

internal static class Desktop
{
    public const int HotkeyMessage = 0x0312;
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")]
    public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect bounds);
    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref Input info);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Size, Tick; }

    public static bool Idle()
    {
        var input = new Input { Size = (uint)Marshal.SizeOf<Input>() };
        return GetLastInputInfo(ref input) && unchecked((uint)Environment.TickCount - input.Tick) >= 60000;
    }

    public static (string App, bool Fullscreen, int Pid) Foreground()
    {
        var window = GetForegroundWindow();
        if (window == IntPtr.Zero) return ("", false, 0);
        GetWindowThreadProcessId(window, out var pid);
        try
        {
            using var process = Process.GetProcessById((int)pid);
            var app = process.ProcessName;
            if (app.Equals("explorer", StringComparison.OrdinalIgnoreCase) && process.MainWindowHandle != window)
                return ("", false, 0);
            var screen = Screen.FromHandle(window).Bounds;
            var fullscreen = pid != Environment.ProcessId && GetWindowRect(window, out var rect) &&
                rect.Left <= screen.Left + 1 && rect.Top <= screen.Top + 1 &&
                rect.Right >= screen.Right - 1 && rect.Bottom >= screen.Bottom - 1;
            return (pid == Environment.ProcessId ? "Аура" : app, fullscreen, (int)pid);
        }
        catch (ArgumentException) { return ("", false, 0); }
        catch (InvalidOperationException) { return ("", false, 0); }
    }

    public static void Open(string path)
    {
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    public static string Capture()
    {
        var bounds = SystemInformation.VirtualScreen;
        using var image = new Bitmap(bounds.Width, bounds.Height);
        using (var graphics = Graphics.FromImage(image))
            graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
        var folder = Path.Combine(Preferences.Folder, "Скриншоты");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss-fff}.png");
        image.Save(file, ImageFormat.Png);
        return file;
    }
}








