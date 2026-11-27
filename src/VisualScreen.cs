using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using Forms = System.Windows.Forms;

namespace Aura;

internal sealed partial class Island
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    private static bool IsScreenQuestion(string command) =>
        Regex.IsMatch(command,
            @"^(?:что|какой|какая|как называется|посмотри|покажи|скажи|опиши|проанализируй|проверь|взгляни|what|which|describe|analy[sz]e|look at)\b.*(?:\bэкран\w*\b|\bscreen\b)");

    private async Task<string> AnalyzeScreen(string question, string language)
    {
        if (verify) return "Команда анализа экрана принята.";

        var foreground = GetForegroundWindow();
        var bounds = (foreground == IntPtr.Zero
            ? Forms.Screen.FromPoint(Forms.Cursor.Position)
            : Forms.Screen.FromHandle(foreground)).Bounds;

        try
        {
            var description = await Task.Run(async () =>
            {
                using var capture = new Bitmap(bounds.Width, bounds.Height);
                using (var graphics = Graphics.FromImage(capture))
                    graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
                var scale = Math.Min(1d, 1152d / Math.Max(bounds.Width, bounds.Height));
                using var frame = new Bitmap(capture, Math.Max(1, (int)(bounds.Width * scale)),
                    Math.Max(1, (int)(bounds.Height * scale)));
                using var jpeg = new MemoryStream();
                frame.Save(jpeg, ImageFormat.Jpeg);
                return await LocalAnswers.DescribeImage(jpeg.ToArray(), question);
            });
            if (string.IsNullOrWhiteSpace(description)) return "Модель не смогла описать этот кадр.";
            if (language == "en") return description;
            try
            {
                return await localAnswers.Ask("Переведи описание изображения на русский без добавления деталей. " +
                    description, settings.Name, CancellationToken.None);
            }
            catch (Exception) { return description; }
        }
        catch (FileNotFoundException) { return "Модель анализа изображений отсутствует."; }
        catch (Exception) { return "Не удалось захватить или проанализировать изображение экрана."; }
    }
}
