using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Aura;

internal sealed partial class LocalAnswers
{
    private static string LegacyModelDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AuraIsland", "Локальный ИИ");

    internal static string DefaultAnswerModelFolder => Path.Combine(AppContext.BaseDirectory, "Локальный ИИ");

    internal static bool HasTextModel(string? folder) => LocateModel(Model, folder) is not null;

    private const long AnswerModelSize = 1117320736;
    private const string AnswerModelSha256 = "6A1A2EB6D15622BF3C96857206351BA97E1AF16C30D7A74EE38970E434E9407E";

    internal static async Task DownloadTextModel(string? folder, CancellationToken cancellation)
    {
        if (HasTextModel(folder)) return;
        var modelDirectory = string.IsNullOrWhiteSpace(folder) ? DefaultAnswerModelFolder : folder;
        var url = "https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct-GGUF/resolve/main/" + Model;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromHours(2));
        var token = timeout.Token;
        Directory.CreateDirectory(modelDirectory);
        var staging = Path.Combine(modelDirectory, $"{Guid.NewGuid():N}.partial");
        var destination = Path.Combine(modelDirectory, Model);
        using var client = new HttpClient();
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is long length && length != AnswerModelSize)
            throw new IOException("Неверный размер модели.");

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var input = await response.Content.ReadAsStreamAsync(token);
        var scratch = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, true);
        try
        {
            await using (scratch)
            {
                var buffer = new byte[128 * 1024];
                int read;
                while ((read = await input.ReadAsync(buffer.AsMemory(), token)) > 0)
                {
                    if (scratch.Position + read > AnswerModelSize) throw new IOException("Неверный размер модели.");
                    hash.AppendData(buffer, 0, read);
                    await scratch.WriteAsync(buffer.AsMemory(0, read), token);
                }
                if (scratch.Position != AnswerModelSize || Convert.ToHexString(hash.GetHashAndReset()) != AnswerModelSha256)
                    throw new IOException("Проверка модели не прошла.");
            }
            File.Move(staging, destination);
        }
        finally { File.Delete(staging); }
    }
}
