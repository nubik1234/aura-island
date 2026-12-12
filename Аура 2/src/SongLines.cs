using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Aura;

internal sealed partial class Island
{
    private long webSample, nativeSample;
    private double nativeRate=1;
    private readonly DispatcherTimer lyricClock = new(){ Interval=TimeSpan.FromMilliseconds(125) };
    private CancellationTokenSource? lyricCancel;
    private string songId="", fullSong="", songHint="";
    private List<(double Time,string Line)> verses=new();

    private static readonly Regex stampPattern=new(@"\[(\d{1,4}):(\d{2})(?:[.:](\d{1,3}))?\]");
    private static List<(double Time,string Line)> ParseSong(string lrc)
    {
        var list=new List<(double Time,string Line)>();
        foreach(var line in lrc.Split('\n'))
        {
            var words=stampPattern.Replace(line,"").Trim();
            foreach(Match m in stampPattern.Matches(line))
            {
                double time=int.Parse(m.Groups[1].Value)*60+int.Parse(m.Groups[2].Value)
                    +int.Parse(m.Groups[3].Value.PadRight(3,'0'))/1000d;
                list.Add((time,words));
            }
        }
        return list.OrderBy(item=>item.Time).ToList();
    }
    private void PaintSong()
    {
        bool web=BrowserBridgeActive;
        var sample=web?webSample:nativeSample;
        var pos=(web?browserPosition:trackPosition).TotalSeconds;
        if(sample>0 && (web?browserPlaying:playing))
            pos+=Math.Clamp(Environment.TickCount64-sample,0,web?6000:4000)/1000d*(web?1:nativeRate);
        int index=verses.FindLastIndex(item=>item.Time<=pos);
        var singing=settings.AutoLyrics && !alarmRinging && songId.Length>0 && (compactWave.Active || BrowserBridgeActive);
        var line=!singing?"":index>=0 && verses[index].Line.Length>0?verses[index].Line:
            verses.Count>0?"♫   •   •   •":fullSong.Length>0?"Текст без синхронизации":songHint;
        var small=At<TextBlock>(pill,"Sung");
        small.Visibility=line.Length>0?Visibility.Visible:Visibility.Collapsed;
        compactTitle.Visibility=line.Length>0?Visibility.Collapsed:Visibility.Visible;
        HighlightLine(index);
        Change(small,line);
        if(screen=="Обзор" && page.Content is FrameworkElement view && view.FindName("SongRow") is TextBlock row)
            Change(row,songExpanded?"":line.Length>0?line:songHint);
        static void Change(TextBlock label,string value)
        {
            if(label.Text==value)return;
            label.Text=value;
            label.ToolTip=value;
            label.BeginAnimation(OpacityProperty,new DoubleAnimation(.22,1,TimeSpan.FromMilliseconds(190)));
        }
    }
    private void SyncSong(bool active)
    {
        var web=BrowserBridgeActive;
        var title=(web?browserTrack:track).Trim();
        var singer=(web?browserArtist:artist).Trim();
        var key=title.Length>0 && singer.Length>0 ? title+"\n"+singer:"";
        var id=active || key==songId ? key : "";
        if(songId!=id)
        {
            lyricCancel?.Cancel();
            lyricClock.Stop();
            verses.Clear();

            songId=id;
            songHint=fullSong=""; RenderWords();
            if(active && settings.AutoLyrics && !verify && id.Length>0 && !(web?browserVideo:mediaVideo))
                _=FetchSong(title,singer);
        }
        PaintSong();
        lyricClock.IsEnabled=verses.Count>0 && IsVisible && (web?browserPlaying:playing);
    }
    private async Task ShowTrackLyrics()
    {
        if(screen!="Обзор")Navigate("Обзор");
        if(!opened)Reveal();
        songExpanded=true;
        EnableWords(true);
        var view=(FrameworkElement)page.Content;
        scroller.ScrollToTop();
        if(songId.Length>0 && fullSong.Length==0 && lyricCancel==null)
        {
            var parts=songId.Split('\n',2);
            if(parts.Length==2)await FetchSong(parts[0],parts[1]);
        }
    }
    private async Task FetchSong(string title,string singer)
    {
        lyricCancel?.Cancel();
        using var requestLife=CancellationTokenSource.CreateLinkedTokenSource(speechLifetime.Token);
        lyricCancel=requestLife;
        var token=requestLife.Token;
        songHint="Ищу текст…"; RenderWords();
        try
        {
            string url="https://lrclib.net/api/get?track_name="+Uri.EscapeDataString(title.Trim())+
                "&artist_name="+Uri.EscapeDataString(singer.Trim());
            using var request=new HttpRequestMessage(HttpMethod.Get,url);
            request.Headers.UserAgent.ParseAdd("AuraIsland/2.2 (https://github.com/nubik1234/aura-island)");
            using var response=await LyricsClient.SendAsync(request,token);
            if(response.StatusCode==System.Net.HttpStatusCode.NotFound){songHint="Текст не найден";return;}
            response.EnsureSuccessStatusCode();
            using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
            if(token.IsCancellationRequested)return;
            string Read(string key)=>json.RootElement.TryGetProperty(key,out var item) && item.ValueKind==JsonValueKind.String ? item.GetString()??"" : "";
            verses=ParseSong(Read("syncedLyrics"));
            fullSong=Read("plainLyrics");
            if(fullSong.Length==0)fullSong=string.Join("\n",verses.Select(v=>v.Line));
            songHint=verses.Count>0?"♫   ·   LRCLIB":fullSong.Length>0?"Текст без синхронизации":"Нет текста для этого трека";
        }
        catch(Exception ex) when(ex is HttpRequestException or JsonException or OperationCanceledException or UriFormatException)
        { if(!token.IsCancellationRequested)songHint="LRCLIB недоступен. Нажми «Текст» ещё раз."; }
        finally
        {
            if(lyricCancel==requestLife)lyricCancel=null;
            if(!token.IsCancellationRequested && !closing)
            {
                RenderWords();
                PaintSong();
                lyricClock.IsEnabled=verses.Count>0 && IsVisible;
            }
        }
    }
    private void IslandOptions(StackPanel panel)
    {
        void Add(string caption,bool value,Action<bool> apply)
        {
            var option=new CheckBox{Content=caption,IsChecked=value};
            option.Click+=(_,_)=>{apply(option.IsChecked==true);Save();Refresh();};
            panel.Children.Add(option);
        }
        Add("Снежная шапка, гирлянда и снег",winterMode,v=>settings.WinterMode=v);
        Add("Пульсация под музыку",settings.PulseIsland,v=>settings.PulseIsland=v);
        Add("Живые глазки вместо стандартного значка",settings.ShowEyes,v=>settings.ShowEyes=v);
        Add("Показывать строки песен автоматически",settings.AutoLyrics,v=>{
            EnableWords(v);
        });
        panel.Children.Add(new TextBlock {Text="Для синхронизации Аура отправляет в LRCLIB название и исполнителя. «♫ Текст» включает показ и для следующих песен. Сворачивание не отключает строки.",Style=(Style)FindResource("Caption")});
    }
}
