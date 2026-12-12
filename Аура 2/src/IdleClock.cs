using System;
using System.Windows;
using System.Windows.Controls;

namespace Aura;

internal sealed partial class Island
{
    private Window? standbyWindow;
    private TextBlock? standbyTime, standbyWeather;

    private void RefreshIdleClock(bool suppress)
    {
        if (closing || verify || hiddenByUser || suppress || !settings.IdleClock || !Desktop.Idle())
        {
            standbyWindow?.Hide();
            return;
        }
        var area = IslandWorkArea();
        if (standbyWindow is null)
        {
            // A passive clock keeps the current application focused.
            standbyTime = new TextBlock { FontSize = 64, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
            standbyWeather = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, FontSize = 17 };
            standbyTime.SetResourceReference(TextBlock.ForegroundProperty, "ThemeInk");
            standbyWeather.SetResourceReference(TextBlock.ForegroundProperty, "ThemeDim");
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(standbyTime);
            stack.Children.Add(standbyWeather);
            var border = new Border { CornerRadius = new CornerRadius(27), Child = stack };
            border.SetResourceReference(Border.BackgroundProperty, "ThemeTop");
            standbyWindow = new Window
            {
                Owner = this, ShowActivated = false, ShowInTaskbar = false, Topmost = true,
                AllowsTransparency = true, Background = System.Windows.Media.Brushes.Transparent,
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Focusable = false,
                Width = 380, Height = 145, Content = border
            };
        }
        standbyTime!.Text = DateTime.Now.ToString("HH:mm");
        standbyWeather!.Text = $"{weather} {weatherTemperature}".Trim();
        standbyWindow.Left = area.Left + (area.Width - standbyWindow.Width) / 2;
        standbyWindow.Top = area.Top + (area.Height - standbyWindow.Height) / 2;
        if (!standbyWindow.IsVisible) standbyWindow.Show();
    }
}
