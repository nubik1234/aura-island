using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Aura;

internal sealed partial class Island
{
    private StackPanel widgetDock = null!;
    private ColumnDefinition widgetColumn = null!;
    private ContentControl inlineTool = null!;
    private Border? desktopWidget, keysWidget;
    private TextBlock? dockClock, dockWeather;
    private DispatcherTimer? keysTimer;

    private void PositionWidgets()
    {
        if (widgetDock is null) return;
        var side = ActualWidth >= 944 && widgetDock.Children.Count > 0;
        var columnWidth = side ? 234 : 0;
        if (widgetColumn.Width.Value == columnWidth && Grid.GetRow(widgetDock) == (side ? 1 : 2)) return;
        widgetColumn.Width = new GridLength(columnWidth);
        Grid.SetRow(widgetDock, side ? 1 : 2);
        Grid.SetColumn(widgetDock, side ? 1 : 0);
        Grid.SetColumnSpan(widgetDock, side ? 1 : 2);
        widgetDock.Margin = side ? new Thickness(14, 0, 0, 0) : new Thickness(0, 4, 0, 0);
    }

    private Border AttachWidget(string title, FrameworkElement content, Action close)
    {
        var card = new Border { Style = (Style)Resources["StudioCard"] };
        var body = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 9) };
        var dismiss = new Button { Content = "×", Padding = new Thickness(8, 2, 8, 2),
            Margin = new Thickness(5, 0, 0, 0), ToolTip = "Открепить виджет" };
        dismiss.Click += (_, _) => { widgetDock.Children.Remove(card); close(); PositionWidgets(); };
        DockPanel.SetDock(dismiss, Dock.Right);
        header.Children.Add(dismiss);
        header.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center });
        body.Children.Add(header);
        body.Children.Add(content);
        card.Child = body;
        widgetDock.Children.Add(card);
        PositionWidgets();
        return card;
    }

    private void ShowDesktopWidget() => AttachDesktopWidget(true);

    private void AttachDesktopWidget(bool reveal)
    {
        if (closing) return;
        if (reveal) Reveal();
        if (desktopWidget is not null) { desktopWidget.BringIntoView(); return; }
        dockClock = new TextBlock { FontSize = 33, FontWeight = FontWeights.SemiBold };
        dockClock.SetResourceReference(TextBlock.ForegroundProperty, "ThemeAccent");
        dockWeather = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 9) };
        dockWeather.SetResourceReference(TextBlock.ForegroundProperty, "ThemeDim");
        var content = new StackPanel();
        content.Children.Add(dockClock);
        content.Children.Add(dockWeather);
        var group = new ComboBox { ItemsSource = settings.Shortcuts.Select(item => item.Group).Distinct().Order().ToArray() };
        var shortcuts = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
        content.Children.Add(group);
        content.Children.Add(shortcuts);
        group.SelectionChanged += (_, _) =>
        {
            shortcuts.Children.Clear();
            if (group.SelectedItem is not string category) return;
            foreach (var item in settings.Shortcuts.Where(item => item.Group == category))
            {
                var button = new Button { Content = new TextBlock { Text = item.Name, TextTrimming = TextTrimming.CharacterEllipsis,
                    TextWrapping = TextWrapping.NoWrap, MaxWidth = 142 }, Margin = new Thickness(0, 0, 4, 5), ToolTip = item.Name };
                button.Click += (_, _) => Launch(item);
                shortcuts.Children.Add(button);
            }
        };
        group.SelectedIndex = group.Items.Count > 0 ? 0 : -1;
        desktopWidget = AttachWidget("Рабочий стол", content, () =>
        {
            desktopWidget = null;
            dockClock = dockWeather = null;
            settings.PinDesktopWidget = false;
            Save();
        });
        if (reveal) { settings.PinDesktopWidget = true; Save(); desktopWidget.BringIntoView(); }
        UpdateDockClock();
    }

    private void UpdateDockClock()
    {
        if (dockClock is null || dockWeather is null) return;
        dockClock.Text = DateTime.Now.ToString("HH:mm");
        dockWeather.Text = string.Join(" · ", new[] { DateTime.Now.ToString("d MMMM"), weather, weatherTemperature }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
    }

    private void ShowKeysWidget() => AttachKeysWidget(true);

    private void AttachKeysWidget(bool reveal)
    {
        if (closing) return;
        if (reveal) Reveal();
        if (keysWidget is not null) { keysWidget.BringIntoView(); return; }
        var keys = new (int Code, string Label)[] { (0x57, "W"), (0x41, "A"), (0x53, "S"), (0x44, "D"),
            (0x10, "Shift"), (0x11, "Ctrl"), (0x20, "Пробел") };
        var layout = new WrapPanel();
        var tiles = keys.Select(key =>
        {
            var text = new TextBlock { Text = key.Label, Margin = new Thickness(9, 5, 9, 5) };
            var tile = new Border { CornerRadius = new CornerRadius(8), Margin = new Thickness(2), Child = text };
            layout.Children.Add(tile);
            return tile;
        }).ToArray();
        keysWidget = AttachWidget("Подсветка WASD", layout, () =>
        {
            keysTimer?.Stop();
            keysTimer = null;
            keysWidget = null;
            settings.PinKeysWidget = false;
            Save();
        });
        keysTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        keysTimer.Tick += (_, _) =>
        {
            for (var index = 0; index < keys.Length; index++)
            {
                var active = GetAsyncKeyState(keys[index].Code) < 0;
                var brush = (System.Windows.Media.Brush)Resources[active ? "ThemeAccent" : "ThemeButton"];
                if (tiles[index].Background == brush) continue;
                tiles[index].Background = brush;
                ((TextBlock)tiles[index].Child).Foreground = (System.Windows.Media.Brush)Resources[active ? "ThemeInkDark" : "ThemeInk"];
            }
        };
        keysWidget.IsVisibleChanged += (_, _) => UpdateWidgetTimers();
        UpdateWidgetTimers();
        if (reveal) { settings.PinKeysWidget = true; Save(); keysWidget.BringIntoView(); }
    }

    private void RestorePinnedWidgets()
    {
        if (settings.PinDesktopWidget) AttachDesktopWidget(false);
        if (settings.PinKeysWidget) AttachKeysWidget(false);
    }

    private void UpdateWidgetTimers()
    {
        if (opened && keysWidget?.IsVisible == true && IsVisible) keysTimer?.Start();
        else keysTimer?.Stop();
    }
}
