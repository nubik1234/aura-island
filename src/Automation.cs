using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace Aura;

internal sealed partial class Island
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "AuraIsland";
    private readonly HashSet<Guid> runningRules = new();
    private readonly Dictionary<(int Pid, string Name), System.Windows.Media.ImageSource?> processIcons = new();
    private readonly Dictionary<string, System.Windows.Media.ImageSource?> executableIcons = new(StringComparer.OrdinalIgnoreCase);
    private FrameworkElement? systemView;
    private bool showAllProcesses;
    private long nextSystemUpdate;

    private static readonly string[] BrowserLabels = { "По умолчанию", "Яндекс", "Chrome", "Edge", "Firefox" };

    private void ConfigureSiteShortcut(FrameworkElement view, TextBox name, TextBox group)
    {
        var url = At<TextBox>(view, "Url");
        var browser = At<ComboBox>(view, "Browser");
        browser.ItemsSource = BrowserLabels;
        browser.SelectedIndex = (int)BrowserChoice.Yandex;
        var autoplay = At<CheckBox>(view, "SitePlay");
        Bind(view, "WavePreset", () =>
        {
            name.Text = "Моя волна";
            url.Text = "https://music.yandex.ru/";
            group.Text = "Сайты";
            browser.SelectedIndex = (int)BrowserChoice.Yandex;
            autoplay.IsChecked = true;
        });
        Bind(view, "SubscriptionsPreset", () =>
        {
            name.Text = "Подписки";
            url.Text = "https://www.youtube.com/feed/subscriptions";
            group.Text = "Сайты";
            autoplay.IsChecked = false;
        });
        Bind(view, "BrowserExtension", () =>
        {
            var folder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Расширение для браузера"));
            if (Directory.Exists(folder)) Desktop.Open(folder);
            else Announce("Расширение находится в папке проекта");
        });
        Bind(view, "AddSite", () =>
        {
            if (!TrySiteUri(url.Text, out var address))
            {
                Announce("Введи адрес сайта с http:// или https://");
                return;
            }
            var label = name.Text.Trim();
            if (label.Length == 0) label = address.IdnHost;
            if (Voice.Normalize(label).Length == 0 || settings.Shortcuts.Any(item =>
                    Voice.Normalize(item.Name) == Voice.Normalize(label)))
            {
                Announce("Укажи уникальное имя ярлыка");
                return;
            }
            if (autoplay.IsChecked == true && !IsYandexMusic(address))
            {
                Announce("Действие «Воспроизвести» доступно для Яндекс Музыки");
                return;
            }
            settings.Shortcuts.Add(new Shortcut(label, address.AbsoluteUri, group.Text.Trim().Length == 0 ?
                "Сайты" : group.Text.Trim(), (BrowserChoice)Math.Max(0, browser.SelectedIndex), autoplay.IsChecked == true));
            Save();
            Navigate("Запуск");
            Announce("Сайт добавлен. Произнеси: открыть " + label);
        });
    }

    private Shortcut? ResolveShortcut(string name)
    {
        Shortcut? Match(string value) => settings.Shortcuts.FirstOrDefault(item =>
        {
            var normalized = Voice.Normalize(item.Name);
            return normalized == value || normalized + "у" == value;
        });
        var exact = Match(name);
        if (exact is not null) return exact;
        var split = name.IndexOf(' ');
        return split > 0 && name[..split] is "файл" or "игру" or "сайт" or "вкладку" or "программу" or "приложение" or "приложения"
            ? Match(name[(split + 1)..]) : null;
    }

    internal static bool TrySiteUri(string input, out Uri address)
    {
        var value = input.Trim();
        if (Uri.TryCreate(value, UriKind.Absolute, out var parsed) &&
            parsed.Scheme is "https" or "http" && parsed.Host.Length > 0 && parsed.UserInfo.Length == 0)
        {
            address = parsed;
            return true;
        }
        address = null!;
        return false;
    }

    private static bool IsYandexMusic(Uri uri) => uri.Scheme == "https" &&
        uri.IdnHost is "music.yandex.ru" or "music.yandex.com" or "music.yandex.kz" or "music.yandex.by";

    private void OpenShortcut(Shortcut shortcut)
    {
        if (IsInstalledShortcut(shortcut.Path))
        {
            var explorer = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
            explorer.ArgumentList.Add(shortcut.Path);
            Process.Start(explorer)?.Dispose();
            return;
        }
        if (!TrySiteUri(shortcut.Path, out var address))
        {
            Desktop.Open(shortcut.Path);
            return;
        }
        if (shortcut.PlayOnSite && IsYandexMusic(address)) address = WithBrowserAction(address, "play");
        var browserPath = BrowserPath(shortcut.Browser);
        if (browserPath is null)
        {
            Desktop.Open(address.AbsoluteUri);
            return;
        }
        var launcher = new ProcessStartInfo(browserPath) { UseShellExecute = false };
        launcher.ArgumentList.Add(address.AbsoluteUri);
        Process.Start(launcher)?.Dispose();
    }

    private static string? BrowserPath(BrowserChoice browser)
    {
        var relative = browser switch
        {
            BrowserChoice.Yandex => @"Yandex\YandexBrowser\Application\browser.exe",
            BrowserChoice.Chrome => @"Google\Chrome\Application\chrome.exe",
            BrowserChoice.Edge => @"Microsoft\Edge\Application\msedge.exe",
            BrowserChoice.Firefox => @"Mozilla Firefox\firefox.exe",
            _ => null
        };
        if (relative is null) return null;
        foreach (var root in new[] { Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            var path = Path.Combine(Environment.GetFolderPath(root), relative);
            if (File.Exists(path)) return path;
        }
        throw new InvalidOperationException($"Браузер «{BrowserLabels[(int)browser]}» не найден");
    }

    private void ConfigureSystem(FrameworkElement view)
    {
        systemView = view;
        nextSystemUpdate = 0;
        var startup = At<CheckBox>(view, "StartWithWindows");
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            startup.IsChecked = key?.GetValue(RunValue) is string command && command == StartupCommand;
        }
        catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException)
        {
            startup.IsEnabled = false;
        }
        startup.Click += (_, _) =>
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(RunKey);
                if (startup.IsChecked == true)
                    key.SetValue(RunValue, StartupCommand, RegistryValueKind.String);
                else if (key.GetValue(RunValue) is string existing && existing == StartupCommand)
                    key.DeleteValue(RunValue, false);
                Announce(startup.IsChecked == true ? "Автозапуск Ауры включён" : "Автозапуск Ауры выключен");
            }
            catch (Exception error) when (error is UnauthorizedAccessException or IOException or
                System.Security.SecurityException or InvalidOperationException)
            {
                startup.IsChecked = startup.IsChecked != true;
                Announce("Windows не сохранила настройку автозапуска");
            }
        };
        var target = At<ComboBox>(view, "Target");
        target.ItemsSource = settings.Shortcuts.OrderBy(item => item.Name).ToArray();
        target.SelectedIndex = 0;
        var trigger = At<ComboBox>(view, "Trigger");
        trigger.ItemsSource = new[] { "При входе в Windows", "Когда запущено приложение" };
        var process = At<ComboBox>(view, "ConditionProcess");
        process.ItemsSource = WindowsMonitor.ProcessNames();
        var processRow = (FrameworkElement)process.Parent;
        void SetTriggerVisibility()
        {
            var visibility = trigger.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
            processRow.Visibility = visibility;
            At<TextBlock>(view, "RuleHint").Visibility = visibility;
        }
        trigger.SelectionChanged += (_, _) => SetTriggerVisibility();
        trigger.SelectedIndex = 0;
        SetTriggerVisibility();
        Bind(view, "SelectProcess", () =>
        {
            var dialog = new OpenFileDialog { Filter = "Приложения (*.exe)|*.exe" };
            if (dialog.ShowDialog(this) == true) process.Text = Path.GetFileNameWithoutExtension(dialog.FileName);
        });
        var all = Bind(view, "AllProcesses", () =>
        {
            showAllProcesses = !showAllProcesses;
            UpdateProcessView(WindowsMonitor.Read());
        });
        all.Content = showAllProcesses ? "Свернуть список" : "Все процессы";
        Bind(view, "AddRule", () =>
        {
            if (target.SelectedItem is not Shortcut selected) { Announce("Выбери ярлык"); return; }
            var condition = trigger.SelectedIndex == 1 ? ProcessKey(process.Text) : "";
            if (trigger.SelectedIndex == 1 && condition.Length == 0)
            { Announce("Выбери или введи имя процесса"); return; }
            if (settings.StartupRules.Any(item => item.ShortcutName == selected.Name &&
                StringComparer.OrdinalIgnoreCase.Equals(item.Process, condition)))
            { Announce("Такое правило уже добавлено"); return; }
            settings.StartupRules.Add(new StartupRule(Guid.NewGuid(), selected.Name, condition));
            Save();
            PopulateRules(view);
            Announce(condition.Length == 0 && startup.IsChecked != true
                ? "Правило сохранено. Включи автозапуск Ауры для входа в Windows."
                : "Правило сохранено");
        });
        PopulateRules(view);
        UpdateProcessView(WindowsMonitor.Read());
    }

    private static string StartupCommand => Environment.ProcessPath is { } path && path.EndsWith("Aura.exe", StringComparison.OrdinalIgnoreCase)
        ? $"\"{path}\" --autostart" : throw new InvalidOperationException("Запусти установленную Ауру");

    private void PopulateRules(FrameworkElement view) => At<ItemsControl>(view, "Rules").ItemsSource =
        settings.StartupRules.Select(item => new RuleEntry(this, item)).ToArray();

    private sealed class RuleEntry(Island island, StartupRule rule)
    {
        public string Label => (rule.Process.Length == 0 ? "Вход в Windows" : rule.Process) + " → " + rule.ShortcutName;
        public ICommand Remove => new ClickCommand(() =>
        {
            island.settings.StartupRules.RemoveAll(item => item.Id == rule.Id);
            island.runningRules.Remove(rule.Id);
            island.Save();
            if (island.systemView is { } view) island.PopulateRules(view);
        });

        public bool Enabled
        {
            get => island.settings.StartupRules.FirstOrDefault(item => item.Id == rule.Id)?.Enabled ?? false;
            set
            {
                var index = island.settings.StartupRules.FindIndex(item => item.Id == rule.Id);
                if (index < 0) return;
                island.settings.StartupRules[index] = rule with { Enabled = value };
                if (!value) island.runningRules.Remove(rule.Id);
                island.Save();
            }
        }
    }

    private static string ProcessKey(string value)
    {
        var name = Path.GetFileName(value.Trim().Trim('"'));
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    private void RunSignInRules()
    {
        if (!Environment.GetCommandLineArgs().Contains("--autostart", StringComparer.Ordinal)) return;
        foreach (var rule in settings.StartupRules.Where(item => item.Enabled && item.Process.Length == 0).ToArray())
            RunRule(rule);
    }

    private void UpdateAutomationAndSystem()
    {
        if (verify || uptime.ElapsedMilliseconds < nextSystemUpdate) return;
        nextSystemUpdate = uptime.ElapsedMilliseconds + 2200;
        var rules = settings.StartupRules.Where(item => item.Enabled && item.Process.Length > 0).ToArray();
        if (rules.Length == 0 && systemView is null) return;
        var snapshot = systemView is null ? null : WindowsMonitor.Read();
        if (snapshot is not null) UpdateProcessView(snapshot);
        if (rules.Length == 0) return;
        foreach (var rule in rules)
        {
            bool active;
            if (snapshot is not null) active = snapshot.Names.Contains(rule.Process);
            else
            {
                var processes = Process.GetProcessesByName(rule.Process);
                active = processes.Length > 0;
                foreach (var process in processes) process.Dispose();
            }
            if (ShouldRunProcessRule(rule.Id, active)) RunRule(rule);
        }
    }

    private bool ShouldRunProcessRule(Guid id, bool active)
    {
        if (active) return runningRules.Add(id);
        runningRules.Remove(id);
        return false;
    }

    private void RunRule(StartupRule rule)
    {
        var shortcut = settings.Shortcuts.FirstOrDefault(item => item.Name == rule.ShortcutName);
        if (shortcut is not null) Launch(shortcut);
    }

    private System.Windows.Media.ImageSource? ProcessIcon(WindowsMonitor.Row row)
    {
        var key = (row.Pid, row.ProcessName);
        if (!processIcons.TryGetValue(key, out var icon))
        {
            try
            {
                using var process = Process.GetProcessById(row.Pid);
                var path = process.ProcessName == row.ProcessName ? process.MainModule?.FileName : null;
                if (path is not null && !executableIcons.TryGetValue(path, out icon))
                    executableIcons[path] = icon = ReadIcon(path);
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or
                System.ComponentModel.Win32Exception or NotSupportedException) { }
            processIcons[key] = icon;
        }
        return icon ?? Art("apps");
    }

    private sealed record ProcessViewRow(string Name, string Load, System.Windows.Media.ImageSource? Icon);

    private void UpdateProcessView(WindowsMonitor.Snapshot snapshot)
    {
        if (systemView is not { } view) return;
        At<TextBlock>(view, "SystemUsage").Text =
            $"Процессор {snapshot.CpuText}    ·    Память {snapshot.RamText}    ·    {snapshot.Rows.Length} процессов";
        var alive = snapshot.Rows.Select(row => (row.Pid, row.ProcessName)).ToHashSet();
        foreach (var key in processIcons.Keys.Where(key => !alive.Contains(key)).ToArray())
            processIcons.Remove(key);
        var visible = showAllProcesses ? snapshot.Rows : snapshot.Rows.Take(6);
        At<ItemsControl>(view, "Processes").ItemsSource = visible.Select(row =>
            new ProcessViewRow(row.Name, row.Load, ProcessIcon(row))).ToArray();
        At<Button>(view, "AllProcesses").Content = showAllProcesses ? "Свернуть список" : "Все процессы";
    }
}





