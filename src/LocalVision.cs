using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using LLama;
using LLama.Common;
using LLama.Native;

namespace Aura;

internal sealed partial class LocalAnswers
{
    internal static async Task<string> DescribeImage(byte[] image, string question)
    {
        const string modelName = "SmolVLM2-500M-Video-Instruct-Q8_0.gguf";
        var modelPath = LocateModel(modelName);
        var projectorPath = LocateModel("mmproj-" + modelName);
        if (modelPath is null || projectorPath is null)
            throw new FileNotFoundException("Модель анализа изображений отсутствует.");

        var parameters = new ModelParams(NativeModelPath(modelPath))
        {
            ContextSize = 4096,
            GpuLayerCount = 0,
            Threads = Math.Clamp(Environment.ProcessorCount / 2, 2, 8)
        };
        using var weights = LLamaWeights.LoadFromFile(parameters);
        using var projector = MtmdWeights.LoadFromFile(NativeModelPath(projectorPath), weights,
            MtmdContextParams.Default());
        using var context = weights.CreateContext(parameters);
        var executor = new InteractiveExecutor(context, projector);
        executor.Embeds.Add(projector.LoadMedia(image));
        var marker = NativeApi.MtmdDefaultMarker();
        var safeQuestion = question.Replace("<", " ").Replace(">", " ");
        var prompt = $"User:{marker}Describe what is visibly present in this screenshot. " +
            $"Answer the user's question if the image provides enough evidence: {safeQuestion}. " +
            "Do not invent details. Respond briefly in English.<end_of_utterance>\nAssistant:";
        var response = new StringBuilder();
        await foreach (var fragment in executor.InferAsync(prompt, new InferenceParams
        {
            MaxTokens = 110,
            AntiPrompts = new[] { "<end_of_utterance>", "User:" }
        }))
            response.Append(fragment);
        return response.ToString().Trim();
    }
}
