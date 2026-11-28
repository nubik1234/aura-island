using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Aura;

internal sealed partial class LocalAnswers
{
    private static string ModelDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AuraIsland", "Локальный ИИ");

    internal static bool HasTextModel => LocateModel(Model) is not null;

    internal static async Task DownloadTextModel(CancellationToken cancellation)
    {
        if (HasTextModel) return;
        const long size = 1117320736;
        const string sha256 = "6A1A2EB6D15622BF3C96857206351BA97E1AF16C30D7A74EE38970E434E9407E";
        var url = "https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct-GGUF/resolve/main/" + Model;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromHours(2));
        var token = timeout.Token;
        Directory.CreateDirectory(ModelDirectory);
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.ReadWrite,
            Share = FileShare.None,
            Options = FileOptions.Asynchronous | FileOptions.DeleteOnClose,
        };
        var staging = Path.Combine(ModelDirectory, $"{Guid.NewGuid():N}.partial");
        using var client = new HttpClient();
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is long length && length != size)
            throw new IOException("Неверный размер модели.");

        await using var scratch = new FileStream(staging, options);
        await using var input = await response.Content.ReadAsStreamAsync(token);
        var buffer = new byte[128 * 1024];
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int read;
        while ((read = await input.ReadAsync(buffer.AsMemory(), token)) > 0)
        {
            if (scratch.Position + read > size) throw new IOException("Неверный размер модели.");
            hash.AppendData(buffer, 0, read);
            await scratch.WriteAsync(buffer.AsMemory(0, read), token);
        }
        if (scratch.Position != size || Convert.ToHexString(hash.GetHashAndReset()) != sha256)
            throw new IOException("Проверка модели не прошла.");

        scratch.Position = 0;
        var destination = Path.Combine(ModelDirectory, Model);
        var checkedPath = destination + "." + Guid.NewGuid().ToString("N") + ".verified";
        try
        {
            await using (var checkedFile = File.Open(checkedPath, FileMode.CreateNew, FileAccess.Write))
                await scratch.CopyToAsync(checkedFile, token);
            File.Move(checkedPath, destination);
        }
        finally
        {
            File.Delete(checkedPath);
        }
    }
}
