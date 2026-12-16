using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Whisper.net;

namespace Aura;

internal sealed class MultilingualSpeech : IDisposable
{
    private readonly SemaphoreSlim gate = new(1);
    private WhisperFactory? factory;
    private volatile bool closed;

    internal sealed record Result(string Text, string Language);

    internal async Task<Result?> Recognize(byte[] samples, CancellationToken token, string? vocabulary = null)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (closed || samples.Length < 8000) return null;
            return await Task.Run(async () =>
            {
                if (closed) return null;
                factory ??= WhisperFactory.FromPath(LocateModel());
                var builder = factory.CreateBuilder().WithLanguage("auto")
                    .WithThreads(Math.Clamp(Environment.ProcessorCount / 3, 2, 6));
                if (!string.IsNullOrWhiteSpace(vocabulary)) builder.WithPrompt(vocabulary);
                using var processor = builder.Build();
                using var wav = Wave(samples);
                var words = new StringBuilder();
                var language = "";
                await foreach (var segment in processor.ProcessAsync(wav, token).ConfigureAwait(false))
                {
                    words.Append(segment.Text);
                    language = segment.Language;
                }
                var text = words.ToString().Trim();
                return text.Length > 0 && language is "ru" or "en" ? new Result(text, language) : null;
            }, token).ConfigureAwait(false);
        }
        finally
        {
            if (closed) { factory?.Dispose(); factory = null; }
            gate.Release();
        }
    }

    internal static string ModelPath => LocateModel();

    private static string LocateModel()
    {
        if (Island.InstalledVoiceDirectory is { Length: > 0 } installed)
        {
            var selected = Path.Combine(installed, "ggml-base.bin");
            if (File.Exists(selected)) return selected;
        }
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        for (var level = 0; folder is not null && level < 4; level++, folder = folder.Parent)
        {
            var path = Path.Combine(folder.FullName, "Голос", "ggml-base.bin");
            if (File.Exists(path)) return path;
        }
        throw new FileNotFoundException("Не найдена двуязычная модель речи");
    }

    private static MemoryStream Wave(byte[] samples)
    {
        var result = new MemoryStream(44 + samples.Length);
        using (var writer = new BinaryWriter(result, Encoding.ASCII, true))
        {
            writer.Write("RIFF"u8); writer.Write(36 + samples.Length); writer.Write("WAVEfmt "u8);
            writer.Write(16); writer.Write((short)1); writer.Write((short)1);
            writer.Write(16000); writer.Write(32000); writer.Write((short)2); writer.Write((short)16);
            writer.Write("data"u8); writer.Write(samples.Length); writer.Write(samples);
        }
        result.Position = 0;
        return result;
    }

    public void Dispose()
    {
        closed = true;
        if (!gate.Wait(0)) return;
        try { factory?.Dispose(); factory = null; }
        finally { gate.Release(); }
    }
}

internal sealed partial class Island
{
    private readonly MultilingualSpeech bilingualSpeech = new();
    private readonly CancellationTokenSource speechLifetime = new();
    private readonly SemaphoreSlim speechQueue = new(1);
    private int queuedSpeech;
    private CancellationTokenSource? backgroundDecode;

    private async Task ReceiveSpeech(string fallback, byte[] samples)
    {
        if(reading){Advance(fallback);return;}
        var microphone = voice;
        if (closing || microphone is null || voiceBusy || dictating) return;
        var direct=AddressedVoice(fallback);
        var priority=direct!=null || wakePending;
        if(!priority && queuedSpeech!=0)return;
        if(priority)backgroundDecode?.Cancel();
        var followup=wakePending && DateTimeOffset.Now<=wakeUntil;
        var quick=direct ?? (followup?Voice.Normalize(fallback):"");
        if(backgroundDecode!=null && (direct=="" || IsFastSpeechCommand(quick) || ClearRussianQuestion(quick)))
        {
            Hear(fallback,"ru",followup);
            return;
        }
        if(queuedSpeech>=3)return;
        var arrival = DateTimeOffset.Now;
        var interactionAtArrival = interaction;
        queuedSpeech++;
        await speechQueue.WaitAsync();
        try
        {
            if (closing || voice != microphone || voiceBusy || dictating) return;
            var allowedFollowup = wakePending && arrival <= wakeUntil;
            if (interactionAtArrival != interaction && !allowedFollowup) return;
            var addressed = AddressedVoice(fallback);
            if (addressed == "")
            {
                Hear(fallback);
                return;
            }

            if (allowedFollowup)
                DisplayAssistant(AssistantStage.Thinking, "Распознаю запрос…");

            var fallbackCommand = addressed ?? (allowedFollowup ? Voice.Normalize(fallback) : "");
            if (IsFastSpeechCommand(fallbackCommand) || ClearRussianQuestion(fallbackCommand))
            {
                Hear(fallback, "ru", allowedFollowup);
                return;
            }

            var vocabulary = WindowSpeechVerb(fallbackCommand) is null ? null :
                $"{settings.Name}, Discord, Дискорд, ChatGPT, Чат Джи Пи Ти, Telegram, Steam, Chrome.";
            MultilingualSpeech.Result? recognized = null;
            try
            {
                using var decode=CancellationTokenSource.CreateLinkedTokenSource(speechLifetime.Token);
                if(!priority)backgroundDecode=decode;
                else if(fallbackCommand.Length>0)decode.CancelAfter(TimeSpan.FromSeconds(3));
                try { recognized = await bilingualSpeech.Recognize(samples,decode.Token,vocabulary); }
                catch(OperationCanceledException) when(!speechLifetime.IsCancellationRequested && priority) { }
                finally {if(backgroundDecode==decode)backgroundDecode=null;}
            }
            catch (OperationCanceledException) { return; }
            catch (Exception) { /* The Russian decoder can still provide the transcript. */ }

            if (closing || voice != microphone || voiceBusy || dictating || interactionAtArrival!=interaction && !allowedFollowup) return;
            var transcript = SelectSpeechTranscript(fallback, recognized, allowedFollowup);
            if (transcript is not null)
                Hear(transcript.Text, transcript.Language, allowedFollowup);
            else if (allowedFollowup)
            {
                wakePending = true;
                wakeLimit=DateTimeOffset.Now.AddSeconds(42);
            wakeUntil = DateTimeOffset.Now.AddSeconds(12);
                DisplayAssistant(AssistantStage.Listening, "Не разобрал команду. Повтори, пожалуйста.");
            }
        }
        finally
        {
            queuedSpeech--;
            speechQueue.Release();
        }
    }

    internal static bool ClearRussianQuestion(string text) =>
        Regex.IsMatch(text, @"^(?:кто|что|где|когда|зачем|почему|сколько|какой|какая|какие|какое|как|чем|расскажи|объясни|назови|правда ли|можно ли) [а-я0-9 ]+$")
        && !Regex.IsMatch(text,@"^(?:что|какая|кто|скажи).*на экране") && !text.Contains(" открой ");

    private bool IsFastSpeechCommand(string transcript)
    {
        var command = NormalizeActionPhrase(TranslateEnglishCommand(transcript));
        if (command is "пауза" or "останови музыку" or "поставь музыку на паузу" or "поставь видео на паузу"
            or "продолжи музыку" or "продолжи видео" or "следующий трек" or "включи следующий трек"
            or "предыдущий трек" or "включи предыдущий трек" or "сделай скриншот" or "сделай скрин"
            or "который час" or "сколько времени" or "сбрось таймер")
            return true;

        if (command is "пауза таймера" or "продолжи таймер" or "выключи сигнал" or "покажи текст песни" or "включи мою волну" ||
            Regex.IsMatch(command,@"^(?:поставь|запусти) таймер на [а-я0-9 ]+ (?:минут[уы]?|секунд[уы]?|час(?:а|ов)?)$") ||
            settings.AssistantModes.Any(m=>command=="включи режим "+ModeKey(m.Name) || command=="включи "+ModeKey(m.Name)+" режим"))return true;
        var launch = Regex.Match(command, @"^(?:открой|запусти|перейди на)\s+(.+)$");
        if (!launch.Success) return false;
        var target = launch.Groups[1].Value;
        var app = Regex.Replace(target, @"^(?:приложени[ея]|программу|сайт|вкладку)\s+", "");
        return DesktopAppAlias(app) == "chatgpt" || target is "подписки" or "подпитски" or "подписки на ютубе" or "вкладку подписки" ||
            SpokenSites.Any(site => site.Name == target) ||
            settings.Shortcuts.Any(shortcut => Voice.Normalize(shortcut.Name) == target);
    }

    private MultilingualSpeech.Result? SelectSpeechTranscript(string fallback, MultilingualSpeech.Result? recognized,
        bool allowedFollowup)
    {
        var addressed = AddressedVoice(fallback);
        var recognizedAddressed = recognized is null ? null : AddressedVoice(recognized.Text);
        var fallbackCommand = addressed ?? (allowedFollowup ? Voice.Normalize(fallback) : "");
        var recognizedCommand = recognizedAddressed ??
            (allowedFollowup && recognized is not null ? Voice.Normalize(recognized.Text) : "");
        if (recognized is not null &&
            (recognizedCommand.Length > 0 && !PreferWindowTranscript(fallbackCommand, recognizedCommand) ||
             recognizedAddressed == "" && fallbackCommand.Length == 0))
            return recognized;
        return !string.IsNullOrEmpty(addressed) || allowedFollowup && fallbackCommand.Length > 0
            ? new MultilingualSpeech.Result(fallback, "ru") : null;
    }

    private static string? WindowSpeechVerb(string command)
    {
        var normalized = NormalizeActionPhrase(TranslateEnglishCommand(command));
        return WindowCommands.Select(item => item.Prefix).Concat(new[] { "открой ", "запусти " })
            .FirstOrDefault(prefix => normalized.StartsWith(prefix, StringComparison.Ordinal));
    }

    private static int WindowTranscriptScore(string target)
    {
        var canonical = NormalizeWindowTarget(target);
        if (canonical == "chatgpt")
            return target is "chatgpt" or "chat gpt" or "чат гпт" ? 3 : 2;
        if (canonical == "discord")
            return Regex.IsMatch(target, @"(?:^|\s)(?:discord|дискорд)(?:\s|$)") ? 3 : 2;
        return canonical != Voice.Normalize(target) && DesktopAppAlias(Voice.Normalize(target)) == canonical ? 2 : 0;
    }

    private static bool PreferWindowTranscript(string fallback, string recognized)
    {
        var verb = WindowSpeechVerb(fallback);
        if (verb is null || WindowSpeechVerb(recognized) != verb) return false;
        var first = NormalizeActionPhrase(TranslateEnglishCommand(fallback))[verb.Length..];
        var second = NormalizeActionPhrase(TranslateEnglishCommand(recognized))[verb.Length..];
        var firstApp = NormalizeWindowTarget(first);
        var secondApp = NormalizeWindowTarget(second);
        return firstApp == secondApp &&
            WindowTranscriptScore(first) > WindowTranscriptScore(second);
    }

    private string? AddressedVoice(string text)
    {
        text = Voice.Normalize(text);
        if (text.StartsWith("hey ", StringComparison.Ordinal)) text = text[4..];
        else if (text.StartsWith("эй ", StringComparison.Ordinal)) text = text[3..];
        var direct = Voice.AddressedTo(text, settings.Name);
        if (direct is not null) return direct;
        var english = RomanizeName(settings.Name);
        var alias = Voice.AddressedTo(text, english);
        if (alias is not null) return alias;
        if(english=="pumba")
        {
            foreach(var variant in new[]{"пумбо","пумбаа","пумпа","пумб","пумбы","пумбэ","pumbaa","pumbo","пумбa"})
                if(Voice.AddressedTo(text,variant) is string rest)return rest;
            var near=Regex.Match(text,@"^(?:тумба|бумба|пума|помба) ((?:который|сколько|почему|расскажи|как|когда|какая|какой|открой|поставь|включи|покажи|скажи|где|кто|что) .+)$");
            if(near.Success)return near.Groups[1].Value;
        }
        return english == "aura" ? Voice.AddressedTo(text, "ora") : null;
    }

    private static string RomanizeName(string name)
    {
        const string russian = "абвгдежзийклмнопрстуфхцчшщъыьэюя";
        string[] latin = { "a","b","v","g","d","e","zh","z","i","y","k","l","m","n","o","p","r","s","t","u","f","kh","ts","ch","sh","shch","","y","","e","yu","ya" };
        return string.Concat(Voice.Normalize(name).Select(character =>
        {
            var index = russian.IndexOf(character);
            return index >= 0 ? latin[index] : character.ToString();
        }));
    }

    private static string TranslateEnglishCommand(string command)
    {
        var target = command.StartsWith("please ", StringComparison.Ordinal) ? command[7..] : command;
        target = Regex.Replace(target, @"(^play (?:the )?|^(?:включи|запусти) )play\s*list\b", "$1плейлист");
        target = target switch
        {
            "next track" or "next song" or "play the next track" or "play the next song" => "следующий трек",
            "previous track" or "previous song" or "play the previous track" or "play the previous song" => "предыдущий трек",
            "pause music" or "pause the music" or "stop music" or "stop the music" => "пауза музыки",
            "play my wave" or "start my wave" or "turn on my wave" => "включи мою волну",
            "resume music" or "play music" => "включи музыку",
            "stop alarm" or "stop the alarm" => "выключи сигнал",
            "what time is it" => "который час",
            "open calculator" or "open the calculator" => "открой калькулятор",
            "open notepad" or "open the notepad" => "открой блокнот",
            "open file explorer" or "open the file explorer" => "открой проводник",
            _ => target
        };
        if (target.StartsWith("press the button ", StringComparison.Ordinal))
        {
            var split = target.LastIndexOf(" in ", StringComparison.Ordinal);
            if (split > "press the button ".Length)
                return "нажми кнопку " + target["press the button ".Length..split] + " в " + target[(split + 4)..];
        }
        var prefixes = new (string English, string Russian)[]
        {
            ("switch to ","переключись на "), ("minimize ","сверни "), ("maximize ","разверни "),
            ("restore window ","восстанови окно "), ("close ","закрой "), ("open ","открой "),
            ("launch ","запусти "), ("find a file ","найди файл "), ("find the file ","найди файл "), ("find file ","найди файл "), ("find folder ","найди папку "), ("go to ","перейди на "), ("play the playlist ","включи плейлист "), ("play playlist ","включи плейлист "), ("start playlist ","включи плейлист "), ("play the плейлист ","включи плейлист "), ("play ","включи "),
            ("add to my todo list ","добавь в список дел "), ("add a task ","добавь задачу ")
        };
        foreach (var (english, russian) in prefixes)
            if (target.StartsWith(english, StringComparison.Ordinal)) return russian + target[english.Length..];
        return target;
    }
}





