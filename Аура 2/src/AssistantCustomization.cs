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
        key ??= ""; // Сохранённый выбор остаётся до возвращения функции.
        if (avatarImages.TryGetValue(key, out var cached)) return cached;
        var avatar = Avatars.FirstOrDefault(item => item.Key == key);
        if (avatar.X == 0 || Art("assistant-avatars") is not BitmapSource atlas) return null;
        var image = new CroppedBitmap(atlas, new Int32Rect(avatar.X - 245, avatar.Y - 245, 490, 490));
        image.Freeze();
        return avatarImages[key] = image;
    }

    private void ConfigureAssistantCustomization(StackPanel section, StackPanel options)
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

        options.Children.Add(new TextBlock { Text = "Поиск в интернете", FontSize = 18, Margin = new Thickness(0,0,0,6) });
        var search = new CheckBox { Content = "По команде «Найди в интернете…»", IsChecked = settings.WebSearch };
        var auto = new CheckBox { Content = "Искать и по справочным вопросам", IsChecked = settings.AutoSearch, IsEnabled = settings.WebSearch };
        search.Click += (_, _) => { settings.WebSearch = auto.IsEnabled = search.IsChecked == true; Save(); };
        auto.Click += (_, _) => { settings.AutoSearch = auto.IsChecked == true; Save(); };
        options.Children.Add(search);
        options.Children.Add(auto);
        options.Children.Add(new TextBlock { Text = "Текст запроса отправляется в Bing или Википедию. Для погоды город передаётся в Open-Meteo.", TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(0,5,0,8) });

        Label("Голосовые режимы");
        var cards=new WrapPanel{Margin=new Thickness(0,5,0,9)};
        section.Children.Add(cards);
        var modes = new ComboBox { Visibility=Visibility.Collapsed, ToolTip = "Сохранённые режимы" };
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
        foreach (var element in new UIElement[] { modes, new TextBlock { Text = "Название голосового режима", FontWeight=FontWeights.SemiBold }, name,
            new TextBlock { Text = "Что открыть · отметь несколько ярлыков из «Запуска»" }, launch, focusChoice, buttons, status })
        {
            if(element is FrameworkElement field) field.Margin=new Thickness(0,5,0,6);
            section.Children.Add(element);
        }
        save.SetResourceReference(StyleProperty,"Accent");
        foreach (var button in new[] { add, save, remove }){
            button.Margin=new Thickness(0,4,9,5);
            buttons.Children.Add(button);
        }
        name.TextChanged+=(_,_)=>{
            if(name.Text.Trim().Length>0)status.Text=$"Скажи «{settings.Name}, включи режим {name.Text.Trim()}»";
        };

        void ListModes(AssistantMode? selected)
        {
            modes.ItemsSource = settings.AssistantModes.ToArray();
            modes.SelectedItem = selected;
            cards.Children.Clear();
            if(settings.AssistantModes.Count==0)cards.Children.Add(Caption2("Создай режим для учёбы, игр или работы."));
            foreach(var mode in settings.AssistantModes){
                var text=new StackPanel{Width=175};
                text.Children.Add(Txt23(mode.Name,16,"ink",true));
                text.Children.Add(Txt23($"Ярлыки · {mode.Targets().Length}"+(mode.Focus?"   ·   Фокус":""),13,"soft"));
                var card=Chip("",()=>modes.SelectedItem=mode);
                var icon=Glyph23(mode.Focus?"\uE708":"\uE768",2,22);
                icon.Margin=new Thickness(0,0,10,0);
                card.Content=Pair23(icon,text);
                card.Tag=mode;
                card.ToolTip="Изменить "+mode.Name+"\n"+string.Join(", ",mode.Targets());
                card.Padding=new Thickness(14,12,14,12);
                cards.Children.Add(card);
                Arrive23(card,Math.Min(6,cards.Children.Count)*25);
            }
            MarkMode();
        }
        void MarkMode(){
            foreach(var card in cards.Children.OfType<Button>()){
                card.SetResourceReference(BorderBrushProperty,Equals(card.Tag,modes.SelectedItem)?"ThemeAccent":"ThemeOutline");
                card.Background=Equals(card.Tag,modes.SelectedItem)?select23:panels23[2];
            }
        }
        modes.SelectionChanged += (_, _) =>
        {
            MarkMode();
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
            remove.IsEnabled=false;name.Focus();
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
