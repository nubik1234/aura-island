using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Vosk;
using Windows.Media.SpeechSynthesis;
using Windows.Storage.Streams;
namespace Aura;
internal sealed partial class Island
{
    internal async Task SpeechCheck(string folder)
    {
        using var log=new StreamWriter(Path.Combine(folder,"Речь.txt")){AutoFlush=true};
        Vosk.Vosk.SetLogLevel(-1);
        using var model=new Model(ModelDirectory);
        log.WriteLine("Пумба в словаре: "+model.FindWord("пумба"));
        using var synth=new SpeechSynthesizer();
        settings.Name="Пумба";
        int passed=0,total=0;
        using var decoder=new VoskRecognizer(model,16000);
        var results=new List<string>();
        var stream=new PhraseBuffer(decoder,AddressedVoice,(t,a)=>results.Add(t),()=>{});
        foreach(var person in SpeechSynthesizer.AllVoices.Where(v=>v.Language.StartsWith("ru-")))
        {
            synth.Voice=person;
            log.WriteLine(person.DisplayName);
            foreach(var text in new[]{"Пумба","Пумба, который час?","Пумба, открой калькулятор","Пумба расскажи почему небо голубое","Пумба какая погода сегодня","Пумба, поставь таймер на пять минут"})
            {
                var audio=await Sample(text);
                foreach(var factor in new[]{1,12})
                {
                    var bytes=new byte[audio.Length];
                    for(int i=0;i<bytes.Length-1;i+=2)
                    {
                        var v=BitConverter.ToInt16(audio,i)/factor;
                        bytes[i]=(byte)v;bytes[i+1]=(byte)(v>>8);
                    }
                    var result=Run(bytes);
                    total++;
                    if(results.Count==1 && AddressedVoice(result)!=null)passed++;
                    else log.WriteLine("FAIL "+text+" / "+factor+" → "+result);
                }
            }
            var begin=await Sample("Пумба расскажи почему");
            var end=await Sample("небо голубое");
            var merged=Run(begin.Concat(new byte[22400]).Concat(end).ToArray());
            log.WriteLine("Пауза 700 мс + паузы синтезатора: "+merged);
            if(results.Count!=1 || !merged.Contains("почему") || !merged.Contains("небо"))throw new InvalidOperationException("pause");
        }
        log.WriteLine($"Обращения: {passed}/{total}");
        if(total==0 || passed!=total || AddressedVoice("пум ба сколько времени")!="сколько времени" ||
            AddressedVoice("тумба стоит у окна")!=null || AddressedVoice("открой музыку")!=null ||
            !ClearRussianQuestion("почему небо голубое"))throw new InvalidOperationException("wake");
        if(Run(new byte[32000*9]).Length>0)throw new InvalidOperationException("silence");
        var checkpoint=System.Diagnostics.Stopwatch.StartNew();
        long first=-1;
        using var timeout=new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(60));
        var answer=await localAnswers.Ask("Что такое радуга? Ответь одним предложением.","Пумба",timeout.Token,
            modelFolder:Path.GetFullPath(Path.Combine(folder,"..","..","Локальный ИИ")),
            progress:_=>{if(first<0)first=checkpoint.ElapsedMilliseconds;});
        log.WriteLine($"Первые фрагменты {first} мс, весь ответ {checkpoint.ElapsedMilliseconds} мс. {answer}");
        if(first<0)throw new InvalidOperationException("stream");
        string Run(byte[] bytes)
        {
            results.Clear();stream.Reset();
            for(int i=0;i<bytes.Length;i+=1600)
            {
                var part=bytes.Skip(i).Take(1600).ToArray();
                stream.Feed(part,part.Length);
            }
            for(int i=0;i<50;i++)stream.Feed(new byte[1600],1600);
            return string.Join(" / ",results);
        }
        async Task<byte[]> Sample(string text)
        {
            using var speech=await synth.SynthesizeTextToStreamAsync(text);
            using var reader=new DataReader(speech.GetInputStreamAt(0));
            await reader.LoadAsync((uint)speech.Size);
            var wave=new byte[speech.Size];
            reader.ReadBytes(wave);
            using var input=new WaveFileReader(new MemoryStream(wave));
            var source=input.ToSampleProvider();
            if(source.WaveFormat.Channels==2)source=new StereoToMonoSampleProvider(source);
            var pcm=new SampleToWaveProvider16(new WdlResamplingSampleProvider(source,16000));
            using var output=new MemoryStream();
            var buffer=new byte[1600];
            int count;
            while((count=pcm.Read(buffer,0,buffer.Length))>0)output.Write(buffer,0,count);
            return output.ToArray();
        }
    }
}
