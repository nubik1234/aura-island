using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Aura;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--verify-voice-install")
        {
            try
            {
                using var russian = new Vosk.Model(Island.ModelDirectory);
                using var bilingual = Whisper.net.WhisperFactory.FromPath(MultilingualSpeech.ModelPath);
                return 0;
            }
            catch (Exception) { return 1; }
        }
        bool nativeMusicCheck = args.Length is 2 or 3 && args[0] == "--verify-native-music";
        bool verify = nativeMusicCheck || args.Length == 2 && (args[0] == "--verify" || args[0]=="--extras" || args[0]=="--studio" || args[0]=="--speech-check");
        using var instance = new Mutex(true, "AuraIsland-Desktop", out var first);
        if (!verify && !first)
        {
            MessageBox.Show("Аура уже запущена. Если это старая версия, закрой её через значок в трее и снова открой Ауру 2.", "Аура 2");
            return 0;
        }
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/Aura;component/Controls.xaml", UriKind.Relative)
        });
        var window = new Island(verify);
        if (verify)
            window.Loaded += async (_, _) =>
            {
                try
                {
                    if(args[0]=="--extras")await window.CheckExtras(args[1]);
                    else if(args[0]=="--speech-check")await window.SpeechCheck(args[1]);
                    else if(args[0]=="--studio") await window.CheckStudio(args[1]);
                    else if (nativeMusicCheck)
                        File.WriteAllText(args[1], await window.VerifyNativeMusic(args.Length == 3 ? args[2] : "Мне нравится") ?? "Плейлист не запущен");
                    else
                        await window.Verify(args[1]);
                    app.Shutdown();
                }
                catch (Exception error)
                {
                    File.WriteAllText(nativeMusicCheck ? args[1] : Path.Combine(args[1], "Ошибка.txt"), error.ToString());
                    app.Shutdown(1);
                }
            };
        return app.Run(window);
    }
}


