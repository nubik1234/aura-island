using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using QRCoder;

namespace Aura;

internal sealed partial class Island
{
    private Window? transferWindow;
    private const int PhoneFileLimit = 24 * 1024 * 1024;
    private const string UploadPage = """
        <!doctype html><html lang="ru"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
        <title>Передача в Ауру</title>
        <style>body{background:#1b1427;color:#fff;font:18px system-ui;margin:2em auto;padding:0 1em;max-width:28em}
        input,button{display:block;margin:1.2em 0;max-width:100%;font:inherit}button{padding:.45em 1em}</style>
        <h1>Передача в Ауру</h1><p>Выбери один файл до 24 МБ.</p>
        <form method="post" enctype="multipart/form-data"><input type="file" name="file" required><button>Отправить</button></form></html>
        """;

    private async Task ShowPhoneTransfer()
    {
        if (transferWindow is not null) { transferWindow.Activate(); return; }
        var adapter = NetworkInterface.GetAllNetworkInterfaces().Where(item =>
            item.OperationalStatus == OperationalStatus.Up && (item.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211))
            .Select(item => item.GetIPProperties())
            .Where(item => item.GatewayAddresses.Any(gateway => gateway.Address.AddressFamily == AddressFamily.InterNetwork))
            .SelectMany(item => item.UnicastAddresses).Select(item => item.Address)
            .FirstOrDefault(ip => ip.AddressFamily == AddressFamily.InterNetwork && IsPrivateLan(ip));
        if (adapter is null) { ShowTextTool("Передача с телефона", "Подключи ПК к локальной сети Wi-Fi или Ethernet."); return; }

        var folder = new Microsoft.Win32.OpenFolderDialog { Title = "Куда сохранить файлы с телефона" };
        if (folder.ShowDialog(this) != true) return;
        var panel = new StackPanel { Margin = new Thickness(15) };
        var status = new TextBlock { Text = "Запускаю приём файлов…", TextWrapping = TextWrapping.Wrap };
        status.SetResourceReference(TextBlock.ForegroundProperty, "ThemeInk");
        var image = new Image { Width = 210, Height = 210 };
        var url = new TextBox { IsReadOnly = true };
        panel.Children.Add(status);
        panel.Children.Add(image);
        panel.Children.Add(url);
        var dialog = ShowToolPanel("Передача с телефона", panel, 435);
        transferWindow = dialog;
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(speechLifetime.Token);
        lifetime.CancelAfter(TimeSpan.FromMinutes(10));
        dialog.Closed += (_, _) => { transferWindow = null; if (!lifetime.IsCancellationRequested) lifetime.Cancel(); };
        try
        {
            var (server, address) = await StartPhoneTransfer(adapter, folder.FolderName, name =>
                Dispatcher.BeginInvoke(new Action(() => status.Text = $"Сохранено: {name}")), lifetime.Token);
            await using (server)
            {
                var png = PngByteQRCodeHelper.GetQRCode(address, QRCodeGenerator.ECCLevel.M, 7);
                using var buffer = new MemoryStream(png);
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = buffer;
                bitmap.EndInit();
                image.Source = bitmap;
                url.Text = address;
                status.Text = "Открой QR на телефоне в той же доверенной сети. Приём работает 10 минут или до закрытия окна.";
                try { await Task.Delay(Timeout.Infinite, lifetime.Token); }
                catch (OperationCanceledException) { }
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await server.StopAsync(stop.Token);
            }
            if (dialog.IsVisible) { status.Text = "Срок ссылки истёк. Открой передачу заново."; image.Source = null; url.Clear(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is IOException or InvalidOperationException or SocketException or UnauthorizedAccessException)
        { if (dialog.IsVisible) status.Text = "Не удалось запустить приём. Проверь подключение к локальной сети."; }
        finally { if (!lifetime.IsCancellationRequested) lifetime.Cancel(); }
    }

    private static bool IsPrivateLan(IPAddress ip)
    {
        var b = ip.GetAddressBytes();
        return b.Length == 4 && (b[0] == 10 || b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 192 && b[1] == 168);
    }

    private static async Task<(WebApplication Server, string Address)> StartPhoneTransfer(IPAddress adapter,
        string folder, Action<string> received, CancellationToken token)
    {
        var secretPath = "/send/" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var busy = new SemaphoreSlim(1);
        var builder = WebApplication.CreateSlimBuilder(Array.Empty<string>());
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Listen(adapter, 0);
            options.Limits.MaxConcurrentConnections = 8;
            options.Limits.MaxRequestBodySize = PhoneFileLimit + 65536;
            options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
        });
        var server = builder.Build();
        server.Run(async context =>
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            if (token.IsCancellationRequested || context.Request.Path.Value != secretPath)
            { context.Response.StatusCode = 404; return; }
            if (HttpMethods.IsGet(context.Request.Method))
            {
                context.Response.ContentType = "text/html; charset=utf-8";
                await context.Response.WriteAsync(UploadPage, context.RequestAborted);
                return;
            }
            if (!HttpMethods.IsPost(context.Request.Method) || !context.Request.HasFormContentType)
            { context.Response.StatusCode = 405; return; }
            if (!busy.Wait(0)) { context.Response.StatusCode = 429; return; }
            try
            {
                using var request = CancellationTokenSource.CreateLinkedTokenSource(token, context.RequestAborted);
                request.CancelAfter(TimeSpan.FromMinutes(2));
                var files = (await context.Request.ReadFormAsync(request.Token)).Files;
                if (files.Count != 1 || files[0].Length is <= 0 or > PhoneFileLimit)
                { context.Response.StatusCode = 400; return; }
                var file = files[0];
                var safeName = Path.GetFileName(file.FileName);
                if (safeName.Length is 0 or > 120 || safeName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    safeName = "Файл";
                var name = Guid.NewGuid().ToString("N")[..10] + " — " + safeName.TrimEnd('.', ' ');
                var finalPath = Path.Combine(folder, name);
                var staging = finalPath + ".partial";
                try
                {
                    await using (var output = new FileStream(staging, FileMode.CreateNew,
                        FileAccess.Write, FileShare.None, 65536, useAsync: true))
                        await file.CopyToAsync(output, request.Token);
                    File.Move(staging, finalPath);
                }
                finally { if (File.Exists(staging)) File.Delete(staging); }
                received(name);
                context.Response.ContentType = "text/plain; charset=utf-8";
                await context.Response.WriteAsync("Файл сохранён на ПК.", request.Token);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException)
            { if (!context.Response.HasStarted) context.Response.StatusCode = 400; }
            finally { busy.Release(); }
        });
        try
        {
            await server.StartAsync(token);
            var baseAddress = server.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            return (server, baseAddress + secretPath);
        }
        catch
        {
            await server.DisposeAsync();
            throw;
        }
    }
}
