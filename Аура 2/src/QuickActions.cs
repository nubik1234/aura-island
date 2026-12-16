using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Aura;

internal sealed partial class Island
{
    private Window? actionSearch;
    private readonly DispatcherTimer awakeTimer = new();
    private Button? awakeButton;
    private bool stayAwake;
    private const uint Continuous = 0x80000000;
    private const uint SystemRequired = 1;
    private const uint DisplayRequired = 2;

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint flags);

    private bool TryAwakeCommand(string command)
    {
        if (command is "разреши сон" or "выключи не спать") { SetAwake(false); return true; }
        var match = Regex.Match(command, @"^(?:не спать|включи не спать|не давай компьютеру уснуть)(?:\s+(?:на\s+)?(.+))?$");
        if (!match.Success) return false;
        var duration = match.Groups[1].Value;
        if (duration.Length == 0) SetAwake(true);
        else if (Voice.TryReadDelay(duration, out var time, out var rest) && rest.Length == 0)
            SetAwake(true, time);
        else Announce("Укажи длительность. Например: «Не спать на 30 минут».");
        return true;
    }

    private void SetAwake(bool enable, TimeSpan? duration = null, bool announce = true)
    {
        if (!verify && SetThreadExecutionState(Continuous | (enable ? SystemRequired | DisplayRequired : 0)) == 0)
        {
            if (announce) Announce("Windows не применила настройку сна.");
            return;
        }
        stayAwake = enable;
        awakeTimer.Stop();
        if (enable && duration is { } time && time > TimeSpan.Zero)
        {
            awakeTimer.Interval = time;
            awakeTimer.Start();
        }
        if (announce) Announce(enable ? "Режим «Не спать» включён" : "Автоматический сон разрешён");
        if (awakeButton is not null) awakeButton.Content = enable ? "Разрешить сон" : "Не спать";
        if (!closing) Refresh();
    }

    private void RegisterQuickKeys(IntPtr handle)
    {
        Desktop.RegisterHotKey(handle, 2, 0x4003, 0x20); // Ctrl+Alt+Space
        Desktop.RegisterHotKey(handle, 3, 0x4003, 0x77); // Ctrl+Alt+F8
        Desktop.RegisterHotKey(handle, 4, 0x4003, 0x78); // Ctrl+Alt+F9
        Desktop.RegisterHotKey(handle, 5, 0x4003, 0x79); // Ctrl+Alt+F10
    }

    private sealed record SearchAction(string Label, string Keywords, Action Run)
    {
        public override string ToString() => Label;
    }

    private IEnumerable<SearchAction> SearchActions()
    {
        foreach (var tab in navigation)
            yield return new(tab.Name, "открыть вкладка", () => { Reveal(); Navigate(tab.Name); });
        foreach (var item in settings.Shortcuts)
            yield return new(item.Name, "запустить ярлык приложение сайт " + item.Group, () => Launch(item));
        foreach (var mode in settings.AssistantModes)
            yield return new(mode.Name, "включить режим", () => { Reveal(); TryAssistantMode($"включи режим {mode.Name}", interaction); });
        yield return new("Не спать один час", "сон питание экран", () => SetAwake(true, TimeSpan.FromHours(1)));
        yield return new("Разрешить автоматический сон", "выключить не спать", () => SetAwake(false));
        yield return new("Снимок всего экрана", "скриншот", () => _ = Screenshot());
        yield return new("Пауза / продолжить", "музыка плеер", () => _ = MediaControl("toggle"));
        yield return new("Следующий трек", "музыка плеер", () => _ = MediaControl("next"));
        yield return new("Предыдущий трек", "музыка плеер", () => _ = MediaControl("previous"));
        yield return new("Микрофон Discord", "звук голосовой канал", ()=>{if(Studio.Discord&&discordMuted.HasValue)VoiceButton23();else Toast2("Проверь голосовой канал в параметрах связи");});
        yield return new("Микрофон связи Windows", "выключить включить звук", FlipMic);
        yield return new("Найти музыку", "песня трек исполнитель", ShowMusicSearch);
        yield return new("Интернет-радио", "радиостанции эфир", () => _ = ShowRadioStations());
        yield return new("Текст песни", "слова песни lyrics", () => _ = ShowTrackLyrics());
        yield return new("Виджет рабочего стола", "часы погода папка ярлыки", ShowDesktopWidget);
        yield return new("Подсветка WASD", "виджет клавиши стрим", ShowKeysWidget);
        yield return new("Файлы с телефона", "qr загрузка фото", () => _ = ShowPhoneTransfer());
        yield return new("Итоги недели", "активность отчёт статистика", ShowWeeklyReport);
        yield return new("Обрезать снимок", "редактор скриншот", EditScreenshot);
        yield return new("Устройства и сеть", "вай фай блютуз заряд яркость vpn", ShowDeviceControls);
        yield return new("Громкость приложений", "микшер аудио", ShowAppMixer);
        yield return new("Настройки звука", "микшер громкость звук", () => TryPcUtilityCommand("открой параметры звука"));
        yield return new("Яркость монитора", "дисплей ddc", () => _ = ShowBrightnessControl());
        yield return new("Обои рабочего стола", "фон картинка", PickDesktopWallpaper);
        yield return new("Настройки экрана", "яркость дисплей", () => TryPcUtilityCommand("открой параметры экрана"));
        yield return new("Настройки сети", "интернет wifi", () => TryPcUtilityCommand("открой настройки сети"));
    }

    private void ShowActionSearch()
    {
        if (actionSearch is not null) { actionSearch.Activate(); return; }
        var entries = SearchActions().ToArray();
        var input = new TextBox { Margin = new Thickness(0, 0, 0, 10), FontSize = 17,
            ToolTip = "Команда, ярлык или настройка" };
        var results = new ListBox { MinHeight = 120, MaxHeight = 300 };
        results.SetResourceReference(Control.ForegroundProperty, "ThemeInk");
        results.SetResourceReference(Control.BackgroundProperty, "ThemeTile");
        var layout = new StackPanel { Margin = new Thickness(17) };
        layout.Children.Add(input);
        layout.Children.Add(results);
        var dialog = new Window
        {
            Title = "Поиск действий Ауры", Width = 480, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, ResizeMode = ResizeMode.NoResize,
            Topmost = true, ShowInTaskbar = false, Content = layout
        };
        dialog.Resources.MergedDictionaries.Add(Resources);
        dialog.SetResourceReference(BackgroundProperty, "ThemeTile");
        actionSearch = dialog;
        dialog.Closed += (_, _) => actionSearch = null;
        void Filter()
        {
            var words = Voice.Normalize(input.Text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            results.ItemsSource = entries.Where(entry => words.All(word =>
                Voice.Normalize(entry.Label + " " + entry.Keywords).Contains(word, StringComparison.Ordinal))).Take(30).ToArray();
            results.SelectedIndex = results.Items.Count > 0 ? 0 : -1;
        }
        void InvokeSelected()
        {
            if (results.SelectedItem is not SearchAction result) return;
            dialog.Close();
            result.Run();
        }
        input.TextChanged += (_, _) => Filter();
        results.MouseDoubleClick += (_, _) => InvokeSelected();
        dialog.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) dialog.Close();
            else if (e.Key == Key.Enter) InvokeSelected();
            else if (input.IsKeyboardFocused && e.Key is Key.Up or Key.Down && results.Items.Count > 0)
            {
                results.SelectedIndex = Math.Clamp(results.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, results.Items.Count - 1);
                results.ScrollIntoView(results.SelectedItem);
            }
            else return;
            e.Handled = true;
        };
        Filter();
        dialog.Show();
        input.Focus();
    }
}
