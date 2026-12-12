using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Aura;

internal sealed partial class Island
{
    private const string InstallerName = "Aura-Setup-x64.exe";
    private static readonly HttpClient UpdateClient = new() { Timeout = TimeSpan.FromSeconds(30) };
    private DispatcherTimer? updateTimer;
    private Forms.ToolStripMenuItem? updateMenu;
    private bool updateBusy;
    private Version? notifiedVersion;
    private sealed record ReleaseUpdate(Version Version, Uri Url, string Hash, long Size);

    private static string ReleaseRepository => typeof(Island).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(item => item.Key == "AuraReleaseRepository")?.Value ?? "";

    private Button? overviewUpdateButton;
    private bool UpdatesEnabled => ReleaseRepository.Length != 0 &&
        File.Exists(Path.Combine(AppContext.BaseDirectory, "install.ini"));

    private void ConfigureOverviewUpdate(FrameworkElement view)
    {
        overviewUpdateButton = Bind(view, "OverviewUpdate", () => _ = CheckUpdates(true));
        overviewUpdateButton.Visibility = UpdatesEnabled ? Visibility.Visible : Visibility.Collapsed;
        if (notifiedVersion is not null) overviewUpdateButton.Content = $"Обновить до {notifiedVersion}";
    }

    private void UpdateButtonText(string text)
    {
        if (overviewUpdateButton is not null) overviewUpdateButton.Content = text;
    }

    private void ConfigureUpdates(Forms.ContextMenuStrip menu)
    {
        if (!UpdatesEnabled) return;
        updateMenu = new Forms.ToolStripMenuItem("Проверить обновления", null, (_, _) => { _ = CheckUpdates(true); });
        menu.Items.Insert(menu.Items.Count - 1, updateMenu);
        tray!.BalloonTipClicked += (_, _) => { if (notifiedVersion is not null) _ = CheckUpdates(true); };
        updateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        updateTimer.Tick += async (_, _) =>
        {
            updateTimer.Interval = TimeSpan.FromHours(6);
            await CheckUpdates(false);
        };
        updateTimer.Start();
    }

    private async Task CheckUpdates(bool manual)
    {
        if (closing || updateBusy) return;
        updateBusy = true;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                $"https://api.github.com/repos/{ReleaseRepository}/releases/latest");
            request.Headers.UserAgent.ParseAdd("AuraIsland/1");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await UpdateClient.SendAsync(request);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var current = typeof(Island).Assembly.GetName().Version!;
            var update = ReadRelease(json.RootElement, ReleaseRepository,
                new Version(current.Major, current.Minor, current.Build));
            if (update is null)
            {
                notifiedVersion = null;
                UpdateButtonText("Проверить обновления");
                if (manual) MessageBox.Show("Подходящих обновлений пока нет.", "Аура");
                return;
            }
            if (updateMenu is not null) updateMenu.Text = $"Обновить Ауру до {update.Version}";
            UpdateButtonText($"Обновить до {update.Version}");
            if (manual)
            {
                if (ConfirmUpdate(update.Version)) await InstallUpdate(update);
            }
            else if (notifiedVersion != update.Version)
            {
                notifiedVersion = update.Version;
                tray?.ShowBalloonTip(7000, "Доступно обновление Ауры", $"Версия {update.Version}. Нажми, чтобы обновить.",
                    Forms.ToolTipIcon.Info);
            }
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or JsonException or
            InvalidOperationException or TaskCanceledException or System.ComponentModel.Win32Exception)
        {
            if (manual) MessageBox.Show("Не удалось получить или установить обновление.", "Аура");
        }
        finally { updateBusy = false; }
    }

    private static ReleaseUpdate? ReadRelease(JsonElement release, string repository, Version current)
    {
        var tag = release.GetProperty("tag_name").GetString();
        if (tag is null || !tag.StartsWith('v') || !Version.TryParse(tag[1..], out var version) ||
            version.Build < 0 || version.Revision >= 0 || version <= current) return null;
        foreach (var asset in release.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != InstallerName) continue;
            var expected = $"https://github.com/{repository}/releases/download/{tag}/{InstallerName}";
            if (asset.GetProperty("browser_download_url").GetString() != expected ||
                !asset.TryGetProperty("digest", out var digest)) continue;
            var hash = digest.GetString();
            var size = asset.GetProperty("size").GetInt64();
            if (hash is not null && hash.StartsWith("sha256:", StringComparison.Ordinal) &&
                hash.Length == 71 && hash[7..].All(Uri.IsHexDigit) && size is > 0 and < 2_000_000_000)
                return new ReleaseUpdate(version, new Uri(expected), hash[7..], size);
        }
        return null;
    }

    private static bool ConfirmUpdate(Version version)
    {
        var dialog = new Window { Title = "Обновление Ауры", Width = 380, SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterScreen, Topmost = true };
        var content = new StackPanel { Margin = new Thickness(20) };
        dialog.Content = content;
        content.Children.Add(new TextBlock { Text = $"Доступна Аура {version}. После установки приложение откроется снова.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var apply = new Button { Content = "Обновить", IsDefault = true, Padding = new Thickness(10, 6, 10, 6) };
        apply.Click += (_, _) => dialog.DialogResult = true;
        buttons.Children.Add(apply);
        buttons.Children.Add(new Button { Content = "Позже", IsCancel = true, Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(10, 6, 10, 6) });
        content.Children.Add(buttons);
        return dialog.ShowDialog() == true;
    }

    private async Task DownloadInstaller(ReleaseUpdate update, string file, CancellationToken token)
    {
        using var output = File.Open(file, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        if (output.Length > update.Size) output.SetLength(0);
        if (output.Length == update.Size) return;
        using var request = new HttpRequestMessage(HttpMethod.Get, update.Url);
        if (output.Length > 0) request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(output.Length, null);
        using var response = await UpdateClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        if (response.StatusCode == System.Net.HttpStatusCode.PartialContent)
        {
            var range = response.Content.Headers.ContentRange;
            if (range?.From != output.Length || range?.To != update.Size - 1 || range?.Length != update.Size)
                throw new IOException("Unexpected update range");
        }
        else output.SetLength(0);

        output.Position = output.Length;
        using var input = await response.Content.ReadAsStreamAsync(token);
        var buffer = new byte[131072];
        var percent = -1;
        int count;
        while ((count = await input.ReadAsync(buffer, token)) > 0)
        {
            if (output.Position + count > update.Size) throw new IOException("Unexpected update size");
            await output.WriteAsync(buffer.AsMemory(0, count), token);
            var progress = (int)(output.Position * 100 / update.Size);
            if (progress == percent) continue;
            percent = progress;
            UpdateButtonText($"Загрузка обновления · {percent}%");
        }
        if (output.Length != update.Size) throw new IOException("Incomplete update");
    }

    private async Task InstallUpdate(ReleaseUpdate update)
    {
        var directory = Path.Combine(Preferences.Folder, "Updates", update.Hash);
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, InstallerName);
        if (updateMenu is not null) updateMenu.Text = "Загрузка обновления…";
        UpdateButtonText("Загрузка обновления…");
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(30));
            await DownloadInstaller(update, file, timeout.Token);
            using (var downloaded = File.OpenRead(file))
            {
                var digest = Convert.ToHexString(await SHA256.HashDataAsync(downloaded, timeout.Token));
                if (!digest.Equals(update.Hash, StringComparison.OrdinalIgnoreCase))
                {
                    downloaded.Close();
                    using var invalid = File.Open(file, FileMode.Truncate);
                    throw new IOException("Checksum mismatch");
                }
            }
            if (closing) return;
            var installer = new ProcessStartInfo(file) { UseShellExecute = true };
            foreach (var argument in new[] { "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/AURARESTART=1",
                "/DIR=" + Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory) })
                installer.ArgumentList.Add(argument);
            using var launched = Process.Start(installer) ?? throw new InvalidOperationException("Installer did not start");
            Close();
        }
        finally
        {
            if (!closing)
            {
                if (updateMenu is not null) updateMenu.Text = $"Обновить Ауру до {update.Version}";
                UpdateButtonText($"Обновить до {update.Version}");
            }
        }
    }
}
