using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace Aura;

internal sealed partial class Island
{
    private enum MusicClick { None, Playlist, Play }

    private static async Task<MusicClick> ClickNativeMusicText(string playlist)
    {
        try
        {
            using var process = Process.GetProcessesByName("Яндекс Музыка")
                .FirstOrDefault(item => item.MainWindowHandle != IntPtr.Zero);
            if (process is null) return MusicClick.None;
            var handle = process.MainWindowHandle;
            var title = Voice.Normalize(process.MainWindowTitle);
            var isPlaylist = IsMusicPlaylist(title, playlist);
            if (!isPlaylist && !title.StartsWith("яндекс музыка", StringComparison.Ordinal)) return MusicClick.None;
            if (GetForegroundWindow() != handle)
            {
                if (IsIconic(handle)) ShowWindowAsync(handle, 9);
                if (!SetForegroundWindow(handle)) OpenNewMusic();
                await Task.Delay(180);
            }
            if (GetForegroundWindow() != handle || !GetClientRect(handle, out var rect)) return MusicClick.None;
            var origin = new NativePoint();
            if (!ClientToScreen(handle, ref origin)) return MusicClick.None;
            var width = rect.Right;
            var height = Math.Min(rect.Bottom, 600);
            if (width < 300 || height < 180) return MusicClick.None;
            var engine = OcrEngine.TryCreateFromLanguage(new Language("ru")) ??
                OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine is null || width > OcrEngine.MaxImageDimension) return MusicClick.None;
            using var capture = new Bitmap(width, height);
            using (var graphics = Graphics.FromImage(capture))
                graphics.CopyFromScreen(origin.X, origin.Y, 0, 0, capture.Size);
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
            using var bitmap = await decoder.GetSoftwareBitmapAsync();
            var result = await engine.RecognizeAsync(bitmap);
            var lines = result.Lines.ToArray();
            var targets = (isPlaylist
                ? lines.SelectMany(line => line.Words).Where(word => Voice.Normalize(word.Text) == "слушать")
                : lines.Where(line => MusicTitleMatches(Voice.Normalize(line.Text), playlist) && line.Words.Count > 0)
                    .Select(line => line.Words[0]))
                .Select(word => word.BoundingRect)
                .Where(target => target.X >= 90 && target.Y >= 40)
                .ToArray();
            if (targets.Length != 1 || GetForegroundWindow() != handle) return MusicClick.None;
            var bounds = targets[0];
            var x = origin.X + (int)(bounds.X + bounds.Width / 2);
            var y = origin.Y + (int)(bounds.Y + bounds.Height / 2);
            if (GetAncestor(WindowFromPoint(new NativePoint { X = x, Y = y }), 2) != handle) return MusicClick.None;
            if (!SetCursorPos(x, y)) return MusicClick.None;
            mouse_event(2, 0, 0, 0, UIntPtr.Zero);
            mouse_event(4, 0, 0, 0, UIntPtr.Zero);
            return isPlaylist ? MusicClick.Play : MusicClick.Playlist;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or COMException
            or System.ComponentModel.Win32Exception) { return MusicClick.None; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr handle, out NativeRect rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr handle, ref NativePoint point);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(NativePoint point);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr handle, uint flags);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint x, uint y, uint data, UIntPtr extra);
}
