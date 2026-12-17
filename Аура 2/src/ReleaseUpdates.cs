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
    private sealed record ReleaseUpdate(Version Version, Uri Url, string Hash, long Size, string Notes);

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
        if(manual)UpdateButtonText("Проверяю обновления…");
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
                if (manual) ShowUpdate("Аура актуальна", $"Установлена версия {current.ToString(3)}. Более свежих обновлений пока нет.");
                return;
            }
            if (updateMenu is not null) updateMenu.Text = $"Обновить Ауру до {update.Version}";
            UpdateButtonText($"Обновить до {update.Version}");
            if (manual)
            {
                ShowUpdate($"Аура {update.Version}",update.Notes,update);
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
            UpdateButtonText("Проверить обновления");
            if (manual) ShowUpdate("Нет связи с GitHub","Проверь подключение и повтори проверку позже.");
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
                return new ReleaseUpdate(version, new Uri(expected), hash[7..], size, release.TryGetProperty("body",out var notes)?notes.GetString()??"":"");
        }
        return null;
    }

    private void ShowUpdate(string title,string notes,ReleaseUpdate? update=null)
    {
        var body=new StackPanel();
        var dialog=AuraDialog("Обновление Ауры",body,475);
        var banner=new StackPanel();
        banner.Children.Add(Txt23(title,26,"ink",true));
        banner.Children.Add(Caption2(update==null?"Проверка обновлений":$"Windows x64   ·   {update.Size/1048576d:F1} МБ   ·   Автоперезапуск"));
        var hero=new DockPanel();
        var emblem=AssetIcon("aura");
        emblem.Width=emblem.Height=44;
        emblem.Margin=new Thickness(0,0,16,0);
        hero.Children.Add(emblem);hero.Children.Add(banner);
        body.Children.Add(Glass23(hero,3,16));
        dialog.Loaded+=(_,_)=>Arrive23(emblem,115);
        if(update!=null){
            var heading=Txt23("Что нового",17,"ink",true);
            heading.Margin=new Thickness(5,16,5,0);
            body.Children.Add(heading);
            if(string.IsNullOrWhiteSpace(notes))notes="Новая версия готова к установке.";
        }
        var description=new TextBlock{Text=System.Text.RegularExpressions.Regex.Replace(notes.Replace("**","").Replace("\r",""),@"(?m)^#{1,6}\s+","").Replace("\n- ","\n• ").Trim().TrimStart('#',' '),FontSize=15,LineHeight=23,TextWrapping=TextWrapping.Wrap};
        body.Children.Add(new ScrollViewer{Content=description,MaxHeight=205,Margin=new Thickness(5,14,5,14),VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        var status=Caption2(update==null?"":"Настройки сохранятся после установки.");
        var bar=new ProgressBar{Minimum=0,Maximum=100,Height=7,Margin=new Thickness(4,10,4,12),Visibility=Visibility.Collapsed,Foreground=iconTint,Background=deep23};
        body.Children.Add(status);body.Children.Add(bar);
        var row=new WrapPanel{Margin=new Thickness(0,13,0,0),HorizontalAlignment=HorizontalAlignment.Right};
        body.Children.Add(row);
        row.Children.Add(Chip(update==null?"Понятно":"Позже",dialog.Close));
        if(update!=null){
            var apply=new Button{Content="Скачать и установить",Padding=new Thickness(16,10,16,10),Margin=new Thickness(8,3,3,3)};
            apply.SetResourceReference(StyleProperty,"Accent");
            Hover23(apply);
            row.Children.Add(apply);
            using var cancel=new CancellationTokenSource();
            dialog.Closed+=(_,_)=>cancel.Cancel();
            apply.Click+=async (_,_)=>{
                if(verify)return;
                row.Visibility=Visibility.Collapsed;bar.Visibility=Visibility.Visible;
                status.Text="Подключение…";
                try{
                    await InstallUpdate(update,cancel.Token,(percent,label)=>{
                        status.Text=label;
                        bar.BeginAnimation(ProgressBar.ValueProperty,new System.Windows.Media.Animation.DoubleAnimation(percent,TimeSpan.FromMilliseconds(160)));
                    });
                }catch(Exception error) when(error is IOException or HttpRequestException or OperationCanceledException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException){
                    if(!cancel.IsCancellationRequested){
                        status.Text="Обновление прервано. Проверь сеть и место на диске.";
                        bar.Visibility=Visibility.Collapsed;row.Visibility=Visibility.Visible;
                    }
                }
            };
            dialog.ShowDialog();
        }else dialog.ShowDialog();
    }

    private async Task DownloadInstaller(ReleaseUpdate update, string file, CancellationToken token, Action<int,string> report)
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
            report(percent,$"Загрузка  ·  {percent}%");
            UpdateButtonText($"Загрузка обновления · {percent}%");
        }
        if (output.Length != update.Size) throw new IOException("Incomplete update");
    }

    private async Task InstallUpdate(ReleaseUpdate update,CancellationToken cancel,Action<int,string> report)
    {
        var directory = Path.Combine(Preferences.Folder, "Updates", update.Hash);
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, InstallerName);
        if (updateMenu is not null) updateMenu.Text = "Загрузка обновления…";
        UpdateButtonText("Загрузка обновления…");
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(TimeSpan.FromMinutes(30));
            await DownloadInstaller(update, file, timeout.Token,report);
            report(100,"Проверяю контрольную сумму…");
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
            timeout.Token.ThrowIfCancellationRequested();
            report(100,"Запускаю установщик…");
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
