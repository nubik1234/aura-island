using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Aura;

internal sealed record AssistantMode(string Name, string ShortcutName, bool Focus)
{
    public string[]? LaunchNames {get;init;}
    public string[] Targets() => (LaunchNames ?? new[]{ShortcutName}).Where(n=>!string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    public override string ToString() => Name;
}

internal sealed partial class Island
{
    private static readonly (string Key, string Label, int X, int Y)[] Avatars =
    {
        ("", "Аура", 0, 0), ("owl", "Чёрная сова", 311, 310),
        ("raccoon", "Енот", 935, 311), ("ghost", "Привидение", 309, 931),
        ("robot", "Робот", 933, 932)
    };
    private readonly Dictionary<string, ImageSource> avatarImages = new();

    private ImageSource? AssistantAvatar(string? key = null)
    {
        key ??= settings.AssistantAvatar;
        if (avatarImages.TryGetValue(key, out var cached)) return cached;
        var avatar = Avatars.FirstOrDefault(item => item.Key == key);
        if (avatar.X == 0 || Art("assistant-avatars") is not BitmapSource atlas) return null;
        var image = new CroppedBitmap(atlas, new Int32Rect(avatar.X - 245, avatar.Y - 245, 490, 490));
        image.Freeze();
        return avatarImages[key] = image;
    }

    private void ConfigureAssistantCustomization(StackPanel section)
    {
        void Label(string text) => section.Children.Add(new TextBlock
        {
            Text = text, FontSize = 17, Margin = new Thickness(0, 8, 0, 5)
        });

        Label("Вкладки боковой панели");
        var tabs = new WrapPanel();
        section.Children.Add(tabs);
        foreach (var item in navigation.Where(item => item.Name is not ("Обзор" or "Параметры")))
        {
            var checkbox = new CheckBox { Content = item.Name, IsChecked = !settings.HiddenTabs.Contains(item.Name),
                Margin = new Thickness(0, 2, 12, 4) };
            checkbox.Click += (_, _) =>
            {
                if (checkbox.IsChecked == true) settings.HiddenTabs.Remove(item.Name);
                else settings.HiddenTabs.Add(item.Name);
                var visible = checkbox.IsChecked == true;
                item.Button.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

                Save();
            };
            tabs.Children.Add(checkbox);
        }

        Label("Значок помощника");
        var avatars = new WrapPanel();
        section.Children.Add(avatars);
        foreach (var avatar in Avatars)
        {
            var option = new RadioButton
            {
                GroupName = "AssistantAvatar", ToolTip = avatar.Label, IsChecked = settings.AssistantAvatar == avatar.Key,
                Margin = new Thickness(0, 2, 9, 4),
                Content = new Image { Width = 36, Height = 36, Source = AssistantAvatar(avatar.Key) ?? ThemedIcon("aura") }
            };
            System.Windows.Automation.AutomationProperties.SetName(option, avatar.Label);
            option.Checked += (_, _) => { settings.AssistantAvatar = avatar.Key; Save(); Refresh(); };
            avatars.Children.Add(option);
        }

        Label("Голосовые режимы");
        var modes = new ComboBox { ToolTip = "Сохранённые режимы" };
        var name = new TextBox { MaxLength = 60, ToolTip = "Название режима" };
        var choices=new WrapPanel();
        var launch=new ScrollViewer{Content=choices,MaxHeight=152,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        foreach(var label in settings.Shortcuts.Select(s=>s.Name).Distinct(StringComparer.OrdinalIgnoreCase))
            choices.Children.Add(new CheckBox{Content=label,Margin=new Thickness(0,5,18,5),ToolTip=label});
        var checks=choices.Children.OfType<CheckBox>().ToList();
        var focusChoice = new CheckBox { Content = "Включать фокус" };
        var buttons = new WrapPanel();
        var add = new Button { Content = "Новый режим" };
        var save = new Button { Content = "Сохранить режим" };
        var remove = new Button { Content = "Удалить режим" };
        var status = new TextBlock { Text = "Пример: «Включи игровой режим»", TextWrapping = TextWrapping.Wrap };
        foreach (var element in new UIElement[] { modes, new TextBlock { Text = "Название" }, name,
            new TextBlock { Text = "Что открыть · отметь несколько ярлыков из «Запуска»" }, launch, focusChoice, buttons, status })
            section.Children.Add(element);
        foreach (var button in new[] { add, save, remove }) buttons.Children.Add(button);

        void ListModes(AssistantMode? selected)
        {
            modes.ItemsSource = settings.AssistantModes.ToArray();
            modes.SelectedItem = selected;
        }
        modes.SelectionChanged += (_, _) =>
        {
            var mode = modes.SelectedItem as AssistantMode;
            name.Text = mode?.Name ?? "";
            var picked = mode?.Targets() ?? Array.Empty<string>();
            foreach(var check in checks)check.IsChecked=picked.Contains((string)check.Content,StringComparer.OrdinalIgnoreCase);
            var missing=picked.Except(checks.Select(c=>(string)c.Content),StringComparer.OrdinalIgnoreCase);
            status.Text=missing.Any()?"Не найдены ярлыки — "+string.Join(", ",missing):"Пример команды — «Включи игровой режим»";
            focusChoice.IsChecked = mode?.Focus == true;
            remove.IsEnabled = mode is not null;
        };
        add.Click += (_, _) =>
        {
            modes.SelectedItem = null; name.Clear(); foreach(var c in checks)c.IsChecked=false; focusChoice.IsChecked=false;
            name.Focus();
        };
        save.Click += (_, _) =>
        {
            var current = modes.SelectedItem as AssistantMode;
            var label = name.Text.Trim();
            var normalized = Voice.Normalize(label);
            if (ModeKey(normalized).Length == 0 || normalized == "режим" || settings.AssistantModes.Any(item => item != current && ModeKey(item.Name) == ModeKey(label)))
            { status.Text = "Введи уникальное название режима."; return; }
            var targets=checks.Where(c=>c.IsChecked==true).Select(c=>(string)c.Content).ToArray();
            var shortcut=targets.FirstOrDefault()??"";
            if (shortcut.Length == 0 && focusChoice.IsChecked != true)
            { status.Text = "Выбери ярлык или включение фокуса."; return; }
            var mode = new AssistantMode(label, shortcut, focusChoice.IsChecked == true){LaunchNames=targets};
            if (current is not null) settings.AssistantModes.Remove(current);
            settings.AssistantModes.Add(mode);
            Save();
            ListModes(mode);
            var spokenName = normalized.StartsWith("режим ", StringComparison.Ordinal) ||
                normalized.EndsWith(" режим", StringComparison.Ordinal) ? mode.Name : "режим " + mode.Name;
            status.Text = $"Скажи «{settings.Name}, включи {spokenName}».";
        };
        remove.Click += (_, _) =>
        {
            if (modes.SelectedItem is not AssistantMode mode) return;
            settings.AssistantModes.Remove(mode);
            Save();
            ListModes(null);
            status.Text = "Режим удалён.";
        };
        ListModes(settings.AssistantModes.FirstOrDefault());
        remove.IsEnabled = modes.SelectedItem is not null;
    }

    private static string ModeKey(string value)
    {
        var normalized = Voice.Normalize(value);
        if (normalized.StartsWith("режим ", StringComparison.Ordinal)) normalized = normalized["режим ".Length..];
        if (normalized.EndsWith(" режим", StringComparison.Ordinal)) normalized = normalized[..^" режим".Length];
        return normalized;
    }

    private bool TryAssistantMode(string command, long current)
    {
        if (!command.StartsWith("включи ", StringComparison.Ordinal)) return false;
        var request = command["включи ".Length..];
        if (!request.StartsWith("режим ", StringComparison.Ordinal) && !request.EndsWith(" режим", StringComparison.Ordinal))
            return false;
        var mode = settings.AssistantModes.FirstOrDefault(item => ModeKey(item.Name) == ModeKey(request));
        if (mode is null)
        {
            SetAssistantStage(AssistantStage.Error, "Такой режим не настроен. Добавь его в параметрах Ауры.");
            return true;
        }

        var failed=new List<string>();
        foreach(var target in mode.Targets())
        {
            var shortcut=settings.Shortcuts.FirstOrDefault(item=>string.Equals(item.Name,target,StringComparison.OrdinalIgnoreCase));
            if(shortcut==null){failed.Add(target);continue;}
            try { if(!verify) OpenShortcut(shortcut); }
            catch(Exception e) when(e is InvalidOperationException or System.ComponentModel.Win32Exception or System.IO.IOException or UnauthorizedAccessException or ArgumentException)
            { failed.Add(target); }
        }
        if(!verify && mode.Focus && !focus.IsRunning)ToggleFocus();
        if(failed.Count>0)SetAssistantStage(AssistantStage.Error,"Не удалось открыть — "+string.Join(", ",failed));
        else ShowCommandResult(Task.FromResult($"Режим «{mode.Name}» включён."),current);
        return true;
    }
}
