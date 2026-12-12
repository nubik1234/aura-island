using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace Aura;

internal sealed partial class Island
{
    private static readonly (string Prefix, string Action)[] WindowCommands =
    {
        ("переключись на ", "switch"), ("покажи окно ", "switch"), ("сверни ", "minimize"),
        ("разверни ", "maximize"), ("восстанови окно ", "restore"), ("закрой ", "close"), ("выйди из ", "close")
    };
    private sealed record WindowMatch(IntPtr Handle, string Name, int Score);

    private bool TryWindowCommand(string command, long current)
    {
        if (command.StartsWith("нажми кнопку ", StringComparison.Ordinal))
        {
            var value = command["нажми кнопку ".Length..];
            var split = value.LastIndexOf(" в ", StringComparison.Ordinal);
            if (split > 0)
                ShowCommandResult(Task.Run(() => PressWindowButton(value[..split], value[(split + 3)..])), current);
            else SetAssistantStage(AssistantStage.Error, "Назови кнопку и приложение: «нажми кнопку … в …».");
            return true;
        }
        foreach (var (prefix, action) in WindowCommands)
        {
            if (!command.StartsWith(prefix, StringComparison.Ordinal)) continue;
            ShowCommandResult(Task.Run(() => ControlWindow(command[prefix.Length..], action)), current);
            return true;
        }
        return false;
    }

    private string ControlWindow(string target, string action)
    {
        var window = FindWindowTarget(target, out var error);
        if (window is null) return error;
        if (verify) return $"Выбрано окно «{window.Name}»";
        if (action == "close")
            return PostMessage(window.Handle, 0x0010, IntPtr.Zero, IntPtr.Zero)
                ? $"Запросил закрытие окна «{window.Name}»" : "Окно не приняло команду закрытия.";
        if (action == "switch")
        {
            if (IsIconic(window.Handle)) ShowWindowAsync(window.Handle, 9);
            return SetForegroundWindow(window.Handle)
                ? $"Переключился на «{window.Name}»" : "Windows не разрешила переключить фокус на это окно.";
        }
        ShowWindowAsync(window.Handle, action == "minimize" ? 6 : action == "maximize" ? 3 : 9);
        return action switch
        {
            "minimize" => $"Сворачиваю «{window.Name}»",
            "maximize" => $"Разворачиваю «{window.Name}»",
            _ => $"Восстанавливаю окно «{window.Name}»"
        };
    }

    private string PressWindowButton(string buttonName, string target)
    {
        var window = FindWindowTarget(target, out var error);
        if (window is null) return error;
        try
        {
            var root = AutomationElement.FromHandle(window.Handle);
            var condition = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button);
            var buttons = root.FindAll(TreeScope.Descendants, condition).Cast<AutomationElement>().Where(item =>
                item.Current.IsEnabled && !item.Current.IsOffscreen &&
                Voice.Normalize(item.Current.Name ?? "") == Voice.Normalize(buttonName)).Take(2).ToArray();
            if (buttons.Length != 1) return buttons.Length == 0 ?
                "Не вижу доступной кнопки с таким названием в этом окне." :
                "В окне несколько одинаковых кнопок. Уточни, какую нажать.";
            if (!buttons[0].TryGetCurrentPattern(InvokePattern.Pattern, out var pattern))
                return "Программа не даёт нажать эту кнопку через Windows.";
            if (!verify) ((InvokePattern)pattern).Invoke();
            return $"Нажимаю «{buttonName}» в «{window.Name}»";
        }
        catch (Exception failure) when (failure is ElementNotAvailableException or InvalidOperationException
            or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        { return "Windows не предоставила доступ к элементам этого окна."; }
    }

    private static string NormalizeWindowTarget(string target)
    {
        var name = Voice.Normalize(target);
        foreach (var prefix in new[] { "окно ", "приложение ", "приложения ", "программу ", "игру " })
            if (name.StartsWith(prefix, StringComparison.Ordinal)) name = name[prefix.Length..];
        if (name.Replace(" ", "") is "дисковод" or "дискриминант" or "дискомфорт" or "дскорд" or "дискорд" or "дискорт")
            return "discord";
        return DesktopAppAlias(name);
    }

    private static WindowMatch? FindWindowTarget(string target, out string error)
    {
        var name = NormalizeWindowTarget(target);
        if (name is "яндекс браузер" or "браузер яндекс") name = "browser";
        else if (name is "яндекс музыку" or "яндекс музыке") name = "яндекс музыка";
        else if (name is "блокнот") name = "notepad";
        else if (name is "проводник") name = "explorer";
        var matches = new List<WindowMatch>();
        EnumWindows((handle, _) =>
        {
            if (!IsWindowVisible(handle)) return true;
            GetWindowThreadProcessId(handle, out var pid);
            if (pid == 0 || pid == Environment.ProcessId) return true;
            var buffer = new StringBuilder(512);
            if (GetWindowText(handle, buffer, buffer.Capacity) == 0) return true;
            try
            {
                using var process = Process.GetProcessById((int)pid);
                var processName = Voice.Normalize(process.ProcessName);
                if (name == "discord" && processName is not ("discord" or "discordptb" or "discordcanary"))
                    return true;
                var title = buffer.ToString();
                var clean = Voice.Normalize(title);
                var score = name == "discord" ? 100 : Math.Max(SimilarNameScore(name, title), SimilarNameScore(name, process.ProcessName));
                if (name.Length > 2 && (" " + clean + " ").Contains(" " + name + " ", StringComparison.Ordinal))
                    score = Math.Max(score, 86);
                if (score > 0) matches.Add(new WindowMatch(handle, title, score));
            }
            catch (Exception failure) when (failure is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
            return true;
        }, IntPtr.Zero);
        var sorted = matches.OrderByDescending(item => item.Score).ToArray();
        if (sorted.Length == 0) { error = "Не нашёл открытое окно с таким названием."; return null; }
        if (sorted.Length > 1 && sorted[0].Score - sorted[1].Score < 5)
        { error = "Нашёл несколько окон: " + string.Join(", ", sorted.Take(3).Select(item => item.Name)) + ". Назови нужное."; return null; }
        error = "";
        return sorted[0];
    }

    private delegate bool WindowVisitor(IntPtr hwnd, IntPtr data);
    [DllImport("user32.dll")]
    private static extern bool EnumWindows(WindowVisitor visit, IntPtr data);
    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hwnd, StringBuilder title, int capacity);
    [DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(IntPtr hwnd, int command);
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr first, IntPtr second);
}


