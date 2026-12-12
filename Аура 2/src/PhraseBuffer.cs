using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Vosk;

namespace Aura;

// All samples are mono 16 kHz, signed 16-bit. Audio stays in RAM.
internal sealed class PhraseBuffer
{
    private readonly VoskRecognizer decoder;
    private readonly Func<string,string?> address;
    private readonly Action<string,byte[]> submit;
    private readonly Action speaking;
    private readonly Queue<byte[]> frames=new();
    private readonly List<string> parts=new();
    private int quiet, sinceProgress, size, pending, waitBytes;
    private double noise=35, gain=1;
    public PhraseBuffer(VoskRecognizer decoder,Func<string,string?> address,Action<string,byte[]> submit,Action speaking)
    {
        this.decoder=decoder;this.address=address;this.submit=submit;this.speaking=speaking;
        decoder.SetMaxAlternatives(4);
    }
    public void Reset()
    {
        decoder.Reset();
        frames.Clear();parts.Clear();size=quiet=pending=sinceProgress=0;
    }
    public void Feed(byte[] buffer,int count)
    {
        if(count<2)return;
        var frame=buffer.AsSpan(0,count).ToArray();
        var pcm=System.Runtime.InteropServices.MemoryMarshal.Cast<byte,short>(frame.AsSpan());
        double energy=0;
        int peak=0;
        foreach(int s in pcm){energy+=(double)s*s;peak=Math.Max(peak,Math.Abs(s));}
        var rms=Math.Sqrt(energy/pcm.Length);
        bool voiced=rms>Math.Max(55,noise*2.7);
        noise+=(Math.Min(rms,900)-noise)*(rms<noise?.1:.003);
        var target=Math.Clamp(15000d/Math.Max(peak,1),1,5);
        if(voiced)gain+= (target-gain)*(target>gain?.35:1);
        var multiplier=Math.Min(gain,32000d/Math.Max(1,peak));
        for(int i=0;i<pcm.Length;i++)pcm[i]=(short)(pcm[i]*multiplier);
        if(voiced)
        {
            quiet=0;
            if(sinceProgress<=0){speaking();sinceProgress=16000;}
        }
        else quiet+=count;
        sinceProgress-=count;
        frames.Enqueue(frame);size+=count;
        while(size>32000*30 && frames.Count>1)size-=frames.Dequeue().Length;
        if(decoder.AcceptWaveform(frame,count))
        {
            using var json=JsonDocument.Parse(decoder.Result());
            decoder.Reset();
            var options=json.RootElement.TryGetProperty("alternatives",out var choices)
                ? choices.EnumerateArray().Select(v=>v.TryGetProperty("text",out var word)?word.GetString()??"":"").ToArray()
                : Array.Empty<string>();
            var text=options.FirstOrDefault()??"";
            if(parts.Count==0 && text.Length>0 && address(text)==null)
            {
                // Use the alternate only for the name, never substitute a different command.
                foreach(var alt in options.Skip(1))
                {
                    var rest=address(alt);
                    if(rest==null || rest.Length==0 && text.Contains(' '))continue;
                    if(rest.Length>0 && !text.EndsWith(" "+rest,StringComparison.Ordinal))continue;
                    text=alt;break;
                }
            }
            if(text.Length>0)parts.Add(text);
            var command=address(text);
            if(parts.Count==1 && (command=="" || (command??text) is "пауза" or "следующий трек" or "предыдущий трек" or "который час" or "останови музыку" or "сколько времени" or "пауза таймера" or "сбрось таймер" or "продолжи таймер" or "выключи сигнал" or "поставь музыку на паузу" or "включи следующий трек"))
            {Flush();return;}
            if(parts.Count==0 && !Voice.HasSpeechLevel(frames.SelectMany(x=>x).ToArray()))
            {Reset();return;}
            if(pending==0)pending=1;
            var last=text.Split(' ').LastOrDefault();
            waitBytes=last is "почему" or "зачем" or "что" or "если" or "как" or "сколько" or "который" or "когда" or "где" or "и" or "а" or "на" or "в" or "для" or "про" or "расскажи" or "скажи" or "поставь" or "открой" or "включи" or "объясни" ? 76800 : 43200;
        }
        if(pending==0)return;
        pending+=count;
        // Allow a second clause after Vosk's own short endpoint.
        if(quiet>=waitBytes || pending>=32000*25)
        {
            using var end=JsonDocument.Parse(decoder.FinalResult());
            var tail=end.RootElement.TryGetProperty("alternatives",out var alternatives)?alternatives.EnumerateArray().FirstOrDefault():default;
            if(tail.ValueKind==JsonValueKind.Object && tail.TryGetProperty("text",out var value) && !string.IsNullOrWhiteSpace(value.GetString()))
                parts.Add(value.GetString()!);
            Flush();
        }
    }
    private void Flush()
    {
        var audio=new byte[size];int offset=0;
        foreach(var frame in frames){frame.CopyTo(audio,offset);offset+=frame.Length;}
        var text=string.Join(" ",parts);
        Reset();
        if(text.Length>0 || Voice.HasSpeechLevel(audio))submit(text,audio);
    }
}
