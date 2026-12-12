using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace Aura;

internal sealed partial class Island
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PhysicalDisplay
    {
        public IntPtr Handle;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name;
    }

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("dxva2.dll")] private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint count);
    [DllImport("dxva2.dll")] private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, uint count, [Out] PhysicalDisplay[] displays);
    [DllImport("dxva2.dll")] private static extern bool DestroyPhysicalMonitors(uint count, PhysicalDisplay[] displays);
    [DllImport("dxva2.dll")] private static extern bool GetMonitorBrightness(IntPtr display, out uint minimum, out uint value, out uint maximum);
    [DllImport("dxva2.dll")] private static extern bool SetMonitorBrightness(IntPtr display, uint value);

    private static double? MonitorBrightness(IntPtr monitor, double? requested = null)
    {
        if (!GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out var count) || count != 1) return null;
        var displays = new PhysicalDisplay[1];
        if (!GetPhysicalMonitorsFromHMONITOR(monitor, count, displays)) return null;
        try
        {
            var display = displays[0].Handle;
            if (!GetMonitorBrightness(display, out var min, out var value, out var max) || min >= max) return null;
            if (requested is null) return 100.0 * (value - (double)min) / (max - min);
            var target = min + (uint)Math.Round((max - min) * Math.Clamp(requested.Value, 0, 100) / 100);
            return SetMonitorBrightness(display, target) ? requested : null;
        }
        finally { DestroyPhysicalMonitors(count, displays); }
    }

    private async Task ShowBrightnessControl()
    {
        var monitor = MonitorFromWindow(new WindowInteropHelper(this).Handle, 2);
        var panel = new StackPanel { Margin = new Thickness(14) };
        var slider = new Slider { Minimum = 0, Maximum = 100, IsEnabled = false, Margin = new Thickness(0, 10, 0, 10) };
        var status = new TextBlock { Text = "Проверяю поддержку яркости монитора…", TextWrapping = TextWrapping.Wrap };
        status.SetResourceReference(TextBlock.ForegroundProperty, "ThemeInk");
        slider.PreviewMouseWheel += (_, e) =>
        {
            if (!slider.IsEnabled) return;
            slider.Value = Math.Clamp(slider.Value + Math.Sign(e.Delta) * 5, 0, 100);
            e.Handled = true;
        };
        var apply = new Button { Content = "Применить", IsEnabled = false };
        var windows = new Button { Content = "Настройки экрана Windows" };
        windows.Click += (_, _) => OpenSystemSetting("ms-settings:display");
        panel.Children.Add(status);
        panel.Children.Add(slider);
        panel.Children.Add(apply);
        panel.Children.Add(windows);
        var dialog = ShowToolPanel("Яркость монитора", panel);
        var initial = await Task.Run(() => MonitorBrightness(monitor));
        if (!dialog.IsVisible) return;
        if (initial is null)
        {
            status.Text = "Монитор не предоставляет управление яркостью через DDC/CI. Открой настройки экрана Windows.";
            return;
        }
        slider.Value = initial.Value;
        slider.IsEnabled = apply.IsEnabled = true;
        status.Text = $"Яркость: {initial.Value:0}%";
        slider.ValueChanged += (_, _) => status.Text = $"Яркость: {slider.Value:0}%";
        apply.Click += async (_, _) =>
        {
            apply.IsEnabled = false;
            var value = slider.Value;
            var changed = await Task.Run(() => MonitorBrightness(monitor, value));
            status.Text = changed is null ? "Монитор не принял настройку." : $"Яркость: {changed.Value:0}%";
            apply.IsEnabled = true;
        };
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", CharSet = CharSet.Unicode)]
    private static extern bool SetSystemWallpaper(uint action, uint parameter, string file, uint flags);

    private void PickDesktopWallpaper()
    {
        var file = new Microsoft.Win32.OpenFileDialog { Filter = "Изображения|*.bmp;*.jpg;*.jpeg;*.png" };
        if (file.ShowDialog(this) != true) return;
        Announce(SetSystemWallpaper(20, 0, file.FileName, 3) ? "Обои рабочего стола применены" : "Windows не приняла этот файл.");
    }
}
