using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading.Tasks;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using Forms = System.Windows.Forms;

namespace Aura;

internal sealed partial class Island
{
    private async Task<string> ReadScreenText()
    {
        if (verify) return "Команда чтения экрана принята.";
        var engine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine is null) return "Windows не нашла установленный язык распознавания текста.";
        var bounds = Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds;
        using var capture = new Bitmap(bounds.Width, bounds.Height);
        using (var graphics = Graphics.FromImage(capture))
            graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
        using var png = new MemoryStream();
        capture.Save(png, ImageFormat.Png);
        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream))
        {
            writer.WriteBytes(png.ToArray());
            await writer.StoreAsync();
            writer.DetachStream();
        }
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var scale = Math.Min(1d, OcrEngine.MaxImageDimension / (double)Math.Max(bounds.Width, bounds.Height));
        var transform = new BitmapTransform
        {
            ScaledWidth = (uint)(bounds.Width * scale),
            ScaledHeight = (uint)(bounds.Height * scale)
        };
        using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore,
            transform, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        var result = await engine.RecognizeAsync(bitmap);
        if (string.IsNullOrWhiteSpace(result.Text)) return "На экране не нашёл читаемого текста.";
        var content = string.Join(Environment.NewLine, System.Linq.Enumerable.Select(result.Lines, line => line.Text));
        return content.Length > 2400 ? content[..2400] + "…" : content;
    }
}
