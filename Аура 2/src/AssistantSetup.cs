using System.Windows;
using System.Windows.Controls;

namespace Aura;

internal sealed partial class Island
{
    private bool AskAssistantName()
    {
        var content = new StackPanel { Margin = new Thickness(20) };
        var input = new TextBox { MaxLength = 40, Margin = new Thickness(0, 10, 0, 12) };
        var save = new Button { Content = "Сохранить", IsDefault = true, IsEnabled = false, Padding = new Thickness(12, 5, 12, 5) };
        content.Children.Add(new TextBlock { Text = "Как зовут помощника?" });
        content.Children.Add(input);
        content.Children.Add(save);
        var dialog = new Window
        {
            Title = "Имя помощника", Owner = this, Content = content, Width = 340,
            SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true
        };
        input.TextChanged += (_, _) => save.IsEnabled = Voice.Normalize(input.Text).Length >= 2;
        save.Click += (_, _) => dialog.DialogResult = true;
        dialog.Loaded += (_, _) => input.Focus();
        if (dialog.ShowDialog() != true) return false;
        settings.Name = input.Text.Trim();
        if (tray is not null) tray.Text = settings.Name;
        Save();
        Refresh();
        return true;
    }
}
