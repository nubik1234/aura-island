using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Storage.Streams;

namespace Aura;

internal sealed partial class Island
{
    private RadioAccessStatus? radioAccess;
    private readonly Dictionary<string, int> batteryWarnings = new();

    private bool TryRadioVoiceCommand(string command, long current)
    {
        if (command is "включи темную тему" or "включи тёмную тему")
        { SetTheme(5); Announce("Тёмная тема включена"); return true; }
        var match = Regex.Match(command, @"^(включи|выключи) (вай фай|вайфай|wi fi|wifi|блютуз|bluetooth)$");
        if (!match.Success) return false;
        var kind = match.Groups[2].Value is "блютуз" or "bluetooth" ? RadioKind.Bluetooth : RadioKind.WiFi;
        ShowCommandResult(ChangeRadio(kind, match.Groups[1].Value == "включи"), current);
        return true;
    }

    private async Task<string> ChangeRadio(RadioKind kind, bool enabled)
    {
        var label = kind == RadioKind.WiFi ? "Wi-Fi" : "Bluetooth";
        if (verify) return $"{label}: {(enabled ? "включить" : "выключить")}";
        try
        {
            var radio = (await Radio.GetRadiosAsync()).FirstOrDefault(item =>
                item.Kind == kind && item.State is RadioState.On or RadioState.Off);
            if (radio is null) return $"Windows не предоставила доступный адаптер {label}.";
            radioAccess ??= await Radio.RequestAccessAsync();
            if (radioAccess != RadioAccessStatus.Allowed ||
                await radio.SetStateAsync(enabled ? RadioState.On : RadioState.Off) != RadioAccessStatus.Allowed)
            {
                radioAccess = null;
                return $"Windows не разрешила изменить {label}.";
            }
            return $"{label}: {(enabled ? "включено" : "выключено")}.";
        }
        catch (Exception error) when (error is COMException or UnauthorizedAccessException or InvalidOperationException)
        { return $"Не удалось изменить состояние {label}."; }
    }

    private void ShowDeviceControls()
    {
        var panel = new StackPanel { Margin = new Thickness(15) };
        var actions = new WrapPanel();
        panel.Children.Add(actions);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 7, 0, 4) };
        status.SetResourceReference(TextBlock.ForegroundProperty, "ThemeInk");
        foreach (var (kind, name) in new[] { (RadioKind.WiFi, "Wi-Fi"), (RadioKind.Bluetooth, "Bluetooth") })
            foreach (var enabled in new[] { true, false })
            {
                var button = new Button { Content = $"{(enabled ? "Включить" : "Выключить")} {name}" };
                button.Click += async (_, _) =>
                {
                    actions.IsEnabled = false;
                    try { status.Text = await ChangeRadio(kind, enabled); }
                    finally { actions.IsEnabled = true; }
                };
                actions.Children.Add(button);
            }
        var vpn = new Button { Content = "VPN Windows" };
        vpn.Click += (_, _) => OpenSystemSetting("ms-settings:network-vpn");
        actions.Children.Add(vpn);
        var brightness = new Button { Content = "Яркость монитора" };
        brightness.Click += (_, _) => _ = ShowBrightnessControl();
        actions.Children.Add(brightness);
        var charge = new Button { Content = "Проверить заряд устройств" };
        actions.Children.Add(charge);
        panel.Children.Add(status);
        var dialog = ShowToolPanel("Устройства и сеть", panel);
        var session = CancellationTokenSource.CreateLinkedTokenSource(speechLifetime.Token);
        dialog.Closed += (_, _) => { session.Cancel(); session.Dispose(); };
        var cancellation = session.Token;
        charge.Click += async (_, _) =>
        {
            charge.IsEnabled = false;
            status.Text = "Читаю заряд доступных Bluetooth LE устройств…";
            try { status.Text = await ReadPeripheralBatteries(cancellation); }
            catch (OperationCanceledException) { }
            catch (Exception error) when (error is COMException or UnauthorizedAccessException or InvalidOperationException)
            { status.Text = "Windows не предоставила данные о заряде устройств."; }
            finally { charge.IsEnabled = true; }
        };
    }

    private void OpenSystemSetting(string uri)
    {
        try { Desktop.Open(uri); }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        { Announce("Не удалось открыть настройки Windows."); }
    }

    private async Task<string> ReadPeripheralBatteries(CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var token = timeout.Token;
        var labels = new List<string>();
        var pc = System.Windows.Forms.SystemInformation.PowerStatus;
        if ((pc.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) == 0 &&
            pc.BatteryLifePercent is >= 0 and <= 1)
            labels.Add($"Аккумулятор ПК: {pc.BatteryLifePercent:P0}");

        try
        {
            var devices = await DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(
                BluetoothConnectionStatus.Connected)).AsTask(token);
            foreach (var info in devices.Where(item => item.Pairing.IsPaired).Take(12))
            {
                using var device = await BluetoothLEDevice.FromIdAsync(info.Id).AsTask(token);
                if (device is null) continue;
                var services = await device.GetGattServicesForUuidAsync(GattServiceUuids.Battery, BluetoothCacheMode.Cached).AsTask(token);
                foreach (var service in services.Services)
                {
                    using (service)
                    {
                        var characteristics = await service.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel,
                            BluetoothCacheMode.Cached).AsTask(token);
                        var characteristic = characteristics.Characteristics.FirstOrDefault();
                        if (characteristic is null) continue;
                        var result = await characteristic.ReadValueAsync(BluetoothCacheMode.Cached).AsTask(token);
                        if (result.Status != GattCommunicationStatus.Success || result.Value.Length != 1) continue;
                        using var reader = DataReader.FromBuffer(result.Value);
                        var level = reader.ReadByte();
                        if (level > 100) continue;
                        labels.Add($"{info.Name}: {level}%");
                        var threshold = level <= 10 ? 10 : level <= 20 ? 20 : 100;
                        if (threshold < batteryWarnings.GetValueOrDefault(info.Id, 100)) Announce($"{info.Name}: осталось {level}%");
                        batteryWarnings[info.Id] = threshold;
                    }
                }
            }
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { }

        return labels.Count == 0 ? "Устройства с доступными данными о заряде не обнаружены." : string.Join("\n", labels);
    }
}
