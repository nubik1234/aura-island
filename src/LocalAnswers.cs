using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LLama;
using LLama.Common;

namespace Aura;

internal sealed partial class LocalAnswers : IDisposable
{
    private const string Model = "qwen2.5-1.5b-instruct-q4_k_m.gguf";
    internal string? ActiveModel { get; private set; }
    private readonly SemaphoreSlim gate = new(1);
    private const int ModelIdleMilliseconds = 45000;
    private readonly bool keepWeights = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes >= 6L * 1024 * 1024 * 1024;
    private readonly Timer idleTimer;
    private LLamaWeights? cachedWeights;
    private string? cachedPath;
    private long expiresAt;
    private volatile bool disposed;

    public LocalAnswers() => idleTimer = new Timer(_ => ReleaseIdleWeights());

    static LocalAnswers()
    {
        LLama.Native.NativeLibraryConfig.All.WithSearchDirectory(AppContext.BaseDirectory)
            .WithCuda(false).WithVulkan(false);
    }

    public async Task<string> Ask(string question, string assistant, CancellationToken token, string language = "ru", string? modelFolder = null)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            return await Task.Run(async () =>
            {
                var path = FindModel(modelFolder);
                var parameters = new ModelParams(path)
                {
                    ContextSize = 2048,
                    GpuLayerCount = 0,
                    Threads = Math.Clamp(Environment.ProcessorCount / 3, 1, 4)
                };
                using var temporaryWeights = keepWeights ? null : LLamaWeights.LoadFromFile(parameters);
                var weights = temporaryWeights ?? GetCachedWeights(path, parameters);
                token.ThrowIfCancellationRequested();
                var executor = new StatelessExecutor(weights, parameters);
                var response = new StringBuilder();
                var cleanedQuestion = question[..Math.Min(1200, question.Length)].Replace("<|", "< |");
                var name = assistant.Replace("<|", "< |");
                var replyLanguage = language == "en" ? "по-английски" : "по-русски";
                var prompt = $"<|im_start|>system\nТы помощник по имени {name}. Отвечай кратко и {replyLanguage}. Говоря о себе по-русски, используй мужской род. Для задач используй обычный текст и символы ×, ÷, ², ³. Пиши каждое решение с новой строки. Не используй LaTeX, знаки доллара для формул и разметку Markdown. Если не знаешь ответа, скажи об этом. Отвечай только на вопрос. Не утверждай, что открыл программу, запустил воспроизведение или выполнил другое действие.<|im_end|>\n" +
                    $"<|im_start|>user\n{cleanedQuestion}<|im_end|>\n<|im_start|>assistant\n";
                await foreach (var fragment in executor.InferAsync(prompt, new InferenceParams
                {
                    MaxTokens = 192,
                    AntiPrompts = new[] { "<|im_end|>", "<|im_start|>" }
                }, token))
                {
                    response.Append(fragment);
                }
                token.ThrowIfCancellationRequested();
                var result = response.ToString().Trim();
                var reasoningEnd = result.LastIndexOf("</think>", StringComparison.OrdinalIgnoreCase);
                if (reasoningEnd >= 0) result = result[(reasoningEnd + "</think>".Length)..].Trim();
                else if (result.StartsWith("<think>", StringComparison.OrdinalIgnoreCase)) result = "";
                return result.Length == 0 ? "Модель вернула пустой ответ." : result;
            }, token).ConfigureAwait(false);
        }
        finally
        {
            if (disposed) ReleaseWeights();
            else if (cachedWeights is not null)
            {
                expiresAt = Environment.TickCount64 + ModelIdleMilliseconds;
                idleTimer.Change(ModelIdleMilliseconds, Timeout.Infinite);
            }
            gate.Release();
        }
    }

    private LLamaWeights GetCachedWeights(string path, ModelParams parameters)
    {
        if (cachedWeights is not null && string.Equals(path, cachedPath, StringComparison.OrdinalIgnoreCase))
            return cachedWeights;
        ReleaseWeights();
        cachedWeights = LLamaWeights.LoadFromFile(parameters);
        cachedPath = path;
        return cachedWeights;
    }

    private void ReleaseIdleWeights()
    {
        if (!gate.Wait(0)) return;
        try
        {
            if (disposed || Environment.TickCount64 >= expiresAt) ReleaseWeights();
        }
        finally { gate.Release(); }
    }

    private void ReleaseWeights()
    {
        cachedWeights?.Dispose();
        cachedWeights = null;
        cachedPath = null;
    }

    private string FindModel(string? modelFolder)
    {
        var path = LocateModel(Model, modelFolder) ?? throw new FileNotFoundException("Локальная модель отсутствует");
        ActiveModel = Model;
        return NativeModelPath(path);
    }

    private static string? LocateModel(string name, string? folderOverride = null)
    {
        if (!string.IsNullOrWhiteSpace(folderOverride))
        {
            var selected = Path.Combine(folderOverride, name);
            return File.Exists(selected) ? selected : null;
        }
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        for (var level = 0; folder is not null && level < 4; level++, folder = folder.Parent)
        {
            var path = Path.Combine(folder.FullName, "Локальный ИИ", name);
            if (File.Exists(path)) return path;
        }
        var downloaded = Path.Combine(LegacyModelDirectory, name);
        return File.Exists(downloaded) ? downloaded : null;
    }

    // Some Windows builds of the inference backend require an ASCII path.
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetShortPathName(string source, StringBuilder target, uint capacity);

    private static string NativeModelPath(string path)
    {
        if (path.All(character => character <= 127)) return path;
        var output = new StringBuilder(2048);
        var length = GetShortPathName(path, output, (uint)output.Capacity);
        return length > 0 && length < output.Capacity ? output.ToString() : path;
    }

    public void Dispose()
    {
        disposed = true;
        _ = DisposeWhenIdle();
    }

    private async Task DisposeWhenIdle()
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            idleTimer.Dispose();
            ReleaseWeights();
        }
        finally { gate.Release(); }
    }
}
