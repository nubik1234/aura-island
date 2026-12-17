using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NAudio.Wave;
using Vosk;

namespace Aura;

internal sealed class Voice : IDisposable
{
    private readonly Model model;
    private readonly VoskRecognizer recognizer;
    private readonly WaveInEvent microphone;
    private readonly object gate = new();
    private bool disposed;
    private bool segmentBlocked;
    public volatile Action<string>? Prompt;
    private Action<string>? activePrompt;
    private int previewBytes;


    public Voice(string path, Action<string, byte[]> phrase, Action<Exception> failed, Func<bool> blocked, Func<string,string?> address, Action speaking)
    {
        Vosk.Vosk.SetLogLevel(-1);
        model = new Model(path);
        try
        {
            recognizer = new VoskRecognizer(model, 16000);
        }
        catch
        {
            model.Dispose();
            throw;
        }
        var stream=new PhraseBuffer(recognizer,address,phrase,speaking);
        microphone = new WaveInEvent { WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 50 };
        microphone.DataAvailable += (_, data) =>
        {
            lock (gate)
            {
                if (disposed) return;
                try
                {
                    if (blocked())
                    {
                        if (!segmentBlocked)
                        {
                            stream.Reset();
                        }
                        segmentBlocked = true;
                        return;
                    }
                    segmentBlocked = false;
                    var prompt=Prompt;
                    if(prompt!=activePrompt){
                        stream.Reset();previewBytes=0;activePrompt=prompt;
                    }
                    if(prompt==null)stream.Feed(data.Buffer,data.BytesRecorded);
                    else
                    {
                        bool end=recognizer.AcceptWaveform(data.Buffer,data.BytesRecorded);
                        previewBytes+=data.BytesRecorded;
                        if(!end && previewBytes<8000)return;
                        previewBytes=0;
                        using var json=JsonDocument.Parse(end?recognizer.Result():recognizer.PartialResult());
                        var root=json.RootElement;
                        if(end && root.TryGetProperty("alternatives",out var options) && options.GetArrayLength()>0)root=options[0];
                        if(root.TryGetProperty(end?"text":"partial",out var value) && value.GetString() is { Length:>0 } words)
                            prompt(words);
                    }
                }
                catch (Exception error) { failed(error); }
            }
        };
        microphone.RecordingStopped += (_, result) =>
        {
            if (result.Exception is { } error) failed(error);
        };
        try { microphone.StartRecording(); }
        catch { Dispose(); throw; }
    }

    internal static bool HasSpeechLevel(byte[] audio)
    {
        var loud = 0;
        for (var offset = 0; offset + 1 < audio.Length; offset += 4)
        {
            var value = (short)(audio[offset] | audio[offset + 1] << 8);
            if (Math.Abs((int)value) > 380 && ++loud > 140) return true;
        }
        return false;
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            microphone.StopRecording();
            microphone.Dispose();
            recognizer.Dispose();
            model.Dispose();
        }
    }

    public static string? ReadSegment(VoskRecognizer decoder, byte[] samples, int count)
    {
        if (!decoder.AcceptWaveform(samples, count)) return null;
        using var result = JsonDocument.Parse(decoder.Result());
        decoder.Reset();
        return result.RootElement.GetProperty("text").GetString();
    }

    public static string Normalize(string text) =>
        Regex.Replace(text.ToLowerInvariant().Replace('ё', 'е'), @"[^\p{L}\d]+", " ").Trim();

    public static string? AddressedTo(string text, string name)
    {
        text = Normalize(text);
        name = Normalize(name);
        if (name.Length == 0) return null;
        if (text == name) return "";
        if (text.StartsWith(name + " ", StringComparison.Ordinal)) return text[(name.Length + 1)..];
        // Vosk can split a name into multiple words, such as «а ура».
        var joinedName = name.Replace(" ", "");
        var length = 0;
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] == ' ') continue;
            if (length >= joinedName.Length || text[index] != joinedName[length++]) return null;
            if (length == joinedName.Length && (index + 1 == text.Length || text[index + 1] == ' '))
                return text[(index + 1)..].TrimStart();
        }
        return null;
    }

    private static readonly Dictionary<string, int> Numbers = new()
    {
        ["ноль"] = 0, ["одна"] = 1, ["одну"] = 1, ["один"] = 1, ["две"] = 2,
        ["два"] = 2, ["три"] = 3, ["четыре"] = 4, ["пять"] = 5, ["шесть"] = 6,
        ["семь"] = 7, ["восемь"] = 8, ["девять"] = 9, ["десять"] = 10, ["одиннадцать"] = 11,
        ["двенадцать"] = 12, ["тринадцать"] = 13, ["четырнадцать"] = 14, ["пятнадцать"] = 15,
        ["шестнадцать"] = 16, ["семнадцать"] = 17, ["восемнадцать"] = 18,
        ["девятнадцать"] = 19, ["двадцать"] = 20, ["тридцать"] = 30, ["сорок"] = 40,
        ["пятьдесят"] = 50, ["шестьдесят"] = 60, ["семьдесят"] = 70,
        ["восемьдесят"] = 80, ["девяносто"] = 90, ["сто"] = 100
    };

    internal static string ClockDigits(string command)
    {
        return Regex.Replace(command,@"\bв ([а-я]+)(?: ([а-я]+))?(?: ([а-я]+))?(?: ([а-я]+))?",m=>{
            var parts=m.Value.Split(' ');
            var i=1;
            int Read(){
                if(i>=parts.Length || !Numbers.TryGetValue(parts[i],out int n))return -1;
                i++;
                if(n%10==0 && i<parts.Length && Numbers.TryGetValue(parts[i],out var unit) && unit<10){n+=unit;i++;}
                return n;
            }
            int h=Read();
            if(h<0)return m.Value;
            int min=Read();
            return "в "+h+(min<0?"":$" {min:00}")+(i<parts.Length?" "+string.Join(" ",parts[i..]):"");
        });
    }

    internal static bool TryReadSpokenPercent(string command, out int value)
    {
        var words = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var index = words.Length - 1;
        if (index >= 0 && words[index] is "процент" or "процента" or "процентов") index--;
        value = 0;
        var found = false;
        while (index >= 0 && Numbers.TryGetValue(words[index--], out var part))
        {
            value += part;
            found = true;
        }
        return found;
    }

    public static bool TryReadDelay(string phrase, out TimeSpan delay, out string rest)
    {
        var words = Normalize(phrase).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var consumed = 0;
        var seconds = 0L;
        while (consumed < words.Length)
        {
            var index = consumed;
            if (consumed > 0 && words[index] == "и") index++;
            long number = 0;
            var counted = false;
            while (index < words.Length && (int.TryParse(words[index], out var value) || Numbers.TryGetValue(words[index], out value)))
            {
                number += value;
                counted = true;
                index++;
            }
            if (index >= words.Length) break;
            var factor = words[index] switch
            {
                "секунда" or "секунду" or "секунды" or "секунд" => 1,
                "минута" or "минуту" or "минуты" or "минут" => 60,
                "час" or "часа" or "часов" => 3600,
                _ => 0
            };
            if (factor == 0) break;
            seconds += (counted ? number : 1) * factor;
            consumed = index + 1;
        }
        rest = string.Join(" ", words.Skip(consumed));
        delay = seconds is > 0 and <= 86400 ? TimeSpan.FromSeconds(seconds) : default;
        return delay > TimeSpan.Zero;
    }

    public static int Duration(string text)
    {
        var number = 0;
        var total = 0;
        var hasNumber = false;
        foreach (var word in Normalize(text).Split(' '))
        {
            if (int.TryParse(word, out var value) || Numbers.TryGetValue(word, out value))
            {
                if (value > 86400 || number > 86400 - value) return 0;
                number += value;
                hasNumber = true;
                continue;
            }
            var units = word.StartsWith("минут") ? 60 : word.StartsWith("секунд") ? 1 :
                word is "час" or "часа" or "часов" ? 3600 : 0;
            if (units == 0) continue;
            total += (hasNumber ? number : 1) * units;
            if (total > 86400) return 0;
            number = 0;
            hasNumber = false;
        }
        return total > 0 ? total : number <= 1440 ? number * 60 : 0;
    }
}







