using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Aura;

internal sealed partial class Island
{
    private const string AppsFolderPrefix = @"shell:AppsFolder\";
    private bool IsInstalledShortcut(string path) => path.StartsWith(AppsFolderPrefix, StringComparison.OrdinalIgnoreCase)
        && path.Length > AppsFolderPrefix.Length;

    private async System.Threading.Tasks.Task AddInstalledShortcut(string customName, string group)
    {
        var installed = await GetInstalledApps();
        if (closing) return;
        if (installed.Length == 0) { Announce("Каталог приложений Windows недоступен"); return; }
        var dialog = new Window
        {
            Owner = this, Title = "Выбрать установленную программу", Width = 430, Height = 405,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var form = new DockPanel { Margin = new Thickness(14) };
        dialog.Content = form;
        var search = new TextBox { Margin = new Thickness(0, 0, 0, 8),
            ToolTip = "Введи название программы" };
        DockPanel.SetDock(search, Dock.Top);
        form.Children.Add(search);
        var add = new Button { Content = "Добавить ярлык", IsDefault = true,
            Margin = new Thickness(0, 8, 0, 0), IsEnabled = false };
        DockPanel.SetDock(add, Dock.Bottom);
        form.Children.Add(add);
        var list = new ListBox { DisplayMemberPath = nameof(InstalledApp.Name) };
        form.Children.Add(list);
        void Filter() => list.ItemsSource = installed.Where(app =>
            app.Name.Contains(search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        search.TextChanged += (_, _) => Filter();
        list.SelectionChanged += (_, _) => add.IsEnabled = list.SelectedItem is InstalledApp;
        Filter();
        dialog.Loaded += (_, _) => search.Focus();
        add.Click += (_, _) =>
        {
            if (list.SelectedItem is not InstalledApp app) return;
            var title = string.IsNullOrWhiteSpace(customName) ? app.Name : customName.Trim();
            if (settings.Shortcuts.Any(item => Voice.Normalize(item.Name) == Voice.Normalize(title)))
            {
                MessageBox.Show(dialog, "Ярлык с таким названием уже есть.", "Запуск");
                return;
            }
            var destination = IsLocalPath(app.AppId) ? app.AppId : AppsFolderPrefix + app.AppId;
            settings.Shortcuts.Add(new Shortcut(title, destination,
                string.IsNullOrWhiteSpace(group) ? "Мои программы" : group.Trim()));
            Save();
            dialog.DialogResult = true;
        };
        if (dialog.ShowDialog() == true) Navigate("Запуск");
    }

    private void RemoveShortcut(Shortcut item)
    {
        if (MessageBox.Show(this, $"Убрать ярлык «{item.Name}» из Ауры? Файл программы останется на компьютере.",
            "Удаление ярлыка", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        settings.Shortcuts.Remove(item);
        for (var index = 0; index < settings.StartupRules.Count; index++)
        {
            var rule = settings.StartupRules[index];
            if (rule.ShortcutName == item.Name) settings.StartupRules[index] = rule with { Enabled = false };
        }
        Save();
        Navigate("Запуск");
        Announce("Ярлык убран");
    }

    private void EditShortcut(Shortcut item)
    {
        var site = TrySiteUri(item.Path, out _);
        var dialog = new Window
        {
            Owner = this, Title = "Настроить ярлык", Width = 480, SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = (System.Windows.Media.Brush)Resources["ThemeTile"]
        };
        foreach (var key in new[] { "ThemeAccent", "ThemeInk", "ThemeInkDark", "ThemeDim", "ThemeButton", "ThemeGlow",
            "ThemeTile", "ThemeField", "ThemeOutline" })
            dialog.Resources[key] = Resources[key];
        dialog.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/Aura;component/Surface.xaml", UriKind.Relative)
        });
        var form = new StackPanel { Margin = new Thickness(20) };
        dialog.Content = form;
        TextBox Field(string label, string value)
        {
            form.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 4, 0, 4) });
            var input = new TextBox { Text = value, MinHeight = 34, Margin = new Thickness(0, 0, 0, 7) };
            form.Children.Add(input);
            return input;
        }
        var name = Field("Имя для голосовой команды", item.Name);
        var group = Field("Группа", item.Group);
        var path = Field(site ? "Адрес сайта" : "Файл или программа", item.Path);
        var browser = new ComboBox { ItemsSource = BrowserLabels, SelectedIndex = (int)item.Browser };
        var play = new CheckBox { Content = "Запускать воспроизведение в Яндекс Музыке", IsChecked = item.PlayOnSite };
        if (site)
        {
            form.Children.Add(new TextBlock { Text = "Браузер" });
            form.Children.Add(browser);
            form.Children.Add(play);
        }
        else
        {
            var browse = new Button { Content = "Выбрать другой файл…", HorizontalAlignment = HorizontalAlignment.Left };
            browse.Click += (_, _) =>
            {
                var picker = new OpenFileDialog();
                if (picker.ShowDialog(dialog) == true) path.Text = picker.FileName;
            };
            form.Children.Add(browse);
        }
        var error = new TextBlock { Margin = new Thickness(0, 5, 0, 5) };
        form.Children.Add(error);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var save = new Button { Content = "Сохранить", IsDefault = true };
        var cancel = new Button { Content = "Отмена", IsCancel = true };
        buttons.Children.Add(save);
        buttons.Children.Add(cancel);
        form.Children.Add(buttons);
        save.Click += (_, _) =>
        {
            var title = name.Text.Trim();
            var destination = path.Text.Trim();
            if (Voice.Normalize(title).Length == 0 || settings.Shortcuts.Any(other =>
                !ReferenceEquals(other, item) && Voice.Normalize(other.Name) == Voice.Normalize(title)))
            { error.Text = "Укажи уникальное имя."; return; }
            if (site ? !TrySiteUri(destination, out _) : !File.Exists(destination) && !IsInstalledShortcut(destination))
            { error.Text = site ? "Укажи действительный адрес сайта." : "Выбери существующий файл."; return; }
            if (site && play.IsChecked == true &&
                (!TrySiteUri(destination, out var address) || !IsYandexMusic(address)))
            { error.Text = "Автовоспроизведение доступно только для Яндекс Музыки."; return; }
            var slot = settings.Shortcuts.IndexOf(item);
            if (slot < 0) return;
            settings.Shortcuts[slot] = new Shortcut(title, destination,
                string.IsNullOrWhiteSpace(group.Text) ? item.Group : group.Text.Trim(),
                site ? (BrowserChoice)Math.Max(0, browser.SelectedIndex) : BrowserChoice.Default, site && play.IsChecked == true);
            for (var index = 0; index < settings.StartupRules.Count; index++)
            {
                var rule = settings.StartupRules[index];
                if (rule.ShortcutName == item.Name) settings.StartupRules[index] = rule with { ShortcutName = title };
            }
            foreach(var mode in settings.AssistantModes.ToArray())
            {
                var targets=mode.Targets();
                if(!targets.Contains(item.Name))continue;
                var renamed=targets.Select(n=>n==item.Name?title:n).ToArray();
                settings.AssistantModes[settings.AssistantModes.IndexOf(mode)]=mode with {ShortcutName=renamed[0],LaunchNames=renamed};
            }
            Save();
            dialog.DialogResult = true;
        };
        if (dialog.ShowDialog() == true) Navigate("Запуск");
    }
}
