using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Interop;
using System.Windows.Threading;
using UI=System.Windows.Automation;
namespace Aura;
internal sealed class WidgetPrefs
{
 public bool On{get;set;} public double X{get;set;}=55; public double Y{get;set;}=110;
 public double Zoom{get;set;}=1;public double Alpha{get;set;}=.96;
 public bool Private{get;set;}
}
internal sealed partial class Island
{
 [DllImport("user32.dll")]private static extern bool SetWindowDisplayAffinity(IntPtr window,uint mode);
 private readonly Dictionary<string,Window> floats=new();
 private readonly Dictionary<string,TextBlock> readouts=new();
 private string script="";
 private string[] lines=Array.Empty<string>();
 private int lineIndex;
 private Voice? readerVoice;
 private bool reading;
 private Window Overlay()
 {
  var w=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,Background=Brushes.Transparent,
   ShowInTaskbar=false,ShowActivated=false,Topmost=true,SizeToContent=SizeToContent.WidthAndHeight,WindowStartupLocation=WindowStartupLocation.Manual};
  w.Resources.MergedDictionaries.Add(Resources);return w;
 }
 private Border WidgetSettings()
 {
  var p=new StackPanel();p.Children.Add(Caption2("На рабочем столе",21));
  p.Children.Add(Caption2("Перетащи карточку за фон. Масштаб и прозрачность меняются сразу. Для скрытия из записи проверь пробное видео.",13));
  var select=new ComboBox{ItemsSource=new[]{"Суфлёр","Музыка","Часы и погода","Система","WASD","Stream Deck","Заметки","Таймер","Текст песни"}};
  var chooser=new System.Windows.Controls.Primitives.UniformGrid{Columns=3};
  p.Children.Add(chooser);
  var options=new StackPanel();p.Children.Add(options);
  foreach(string name in select.Items){
   var info=WidgetLook(name);
   var symbol=Glyph23(info.symbol,info.hue,17);symbol.Margin=new Thickness(0,0,9,0);
   var title=Txt23(name,12,"ink",true);
   var row=new DockPanel();row.Children.Add(symbol);row.Children.Add(title);
   var tab=Glass23(row,info.hue,10);
   chooser.Children.Add(Bare23(tab,()=>select.SelectedItem=name));
  }
  void Load()
  {
   options.Children.Clear();
   var key=(string)select.SelectedItem;
   if(!Studio.Widgets.TryGetValue(key,out var cfg))Studio.Widgets[key]=cfg=new(){Private=key=="Суфлёр",X=55+Studio.Widgets.Count*28,Y=100+Studio.Widgets.Count*42};
   int ix=0;foreach(Button b in chooser.Children){
    var tile=(Border)b.Content;
    tile.BorderThickness=new Thickness(1);tile.BorderBrush=ix++==select.SelectedIndex?Paint23("accent0"):Brushes.Transparent;
   }
   var status=Caption2("");
   var on=Switch2("Показать поверх окон",cfg.On,v=>{if(v)Float(key);else CloseWidget(key);Load();});
   options.Children.Add(on);
   options.Children.Add(Switch2("Исключить из захвата Windows",cfg.Private,v=>{cfg.Private=v;if(cfg.On){CloseWidget(key);Float(key);Load();}}));
   void Range(string label,double min,double max,double value,Action<double> set){
    var bar=new Slider{Minimum=min,Maximum=max,Value=value};
    bar.ValueChanged+=(_,_)=>{set(bar.Value);if(floats.TryGetValue(key,out var w))StyleWidget(w,cfg);Save();};
    options.Children.Add(Caption2(label,13));options.Children.Add(bar);}
   Range("Масштаб",.65,1.8,cfg.Zoom,v=>cfg.Zoom=v);Range("Непрозрачность",.25,1,cfg.Alpha,v=>cfg.Alpha=v);
   options.Children.Add(Chip("Вернуть в центр экрана",()=>{cfg.X=SystemParameters.WorkArea.Width/2-160;cfg.Y=SystemParameters.WorkArea.Height/2-60;if(floats.TryGetValue(key,out var w)){w.Left=cfg.X;w.Top=cfg.Y;}Save();}));
   if(key!="Суфлёр")return;
   var box=new TextBox{Text=script,AcceptsReturn=true,Height=118,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
   options.Children.Add(Caption2("Вставь сценарий или загрузи TXT. Пока идёт чтение, голосовые команды на паузе. Колесо мыши перемещает текст вручную.",13));
   options.Children.Add(box);
   options.Children.Add(Chip("Загрузить TXT",()=>{
    var f=new Microsoft.Win32.OpenFileDialog{Filter="Текст UTF-8|*.txt"};
    if(f.ShowDialog()!=true)return;
    try{if(new FileInfo(f.FileName).Length>1000000){status.Text="Файл больше 1 МБ";return;}box.Text=File.ReadAllText(f.FileName);}
    catch(Exception){status.Text="Не удалось прочитать файл";}}));
   box.TextChanged+=(_,_)=>{script=box.Text;PrepareScript();};
   var start=Chip(reading?"Остановить чтение":"Читать по голосу",()=>{});
   start.Click+=async(_,_)=>{
    if(reading){StopReading();Load();return;}
    if(lines.Length==0){status.Text="Добавь текст сценария";return;}
    if(!cfg.On)Float(key);if(!cfg.On)return;
    reading=true;start.IsEnabled=false;
    void Follow(string phrase)=>Dispatcher.BeginInvoke(new Action(()=>Advance(phrase)));
    try{
     if(voice==null){
      var capture=await Task.Run(()=>new Voice(ModelDirectory,(_,_)=>{},
       e=>Dispatcher.BeginInvoke(new Action(()=>{StopReading();Toast2("Микрофон недоступен");})),()=>false,_=>null,()=>{}));
      if(!reading||closing)capture.Dispose();else {readerVoice=capture;capture.Prompt=Follow;}
     }else voice.Prompt=Follow;
     Load();
    }catch(Exception){StopReading();status.Text="Проверь микрофон и модель речи";start.IsEnabled=true;}
   };
   options.Children.Add(start);options.Children.Add(status);
  }
  select.SelectionChanged+=(_,_)=>Load();select.SelectedIndex=0;return Board(p);
 }
 private void StopReading(){reading=false;if(voice!=null)voice.Prompt=null;readerVoice?.Dispose();readerVoice=null;}
 private void PrepareScript(){
  lines=script.Split('\n').SelectMany(l=>l.Split(' ',StringSplitOptions.RemoveEmptyEntries).Chunk(7).Select(a=>string.Join(" ",a).Trim())).Where(l=>l.Length>0).ToArray();
  lineIndex=0;ReadLine2();
 }
 private void Advance(string text)
 {
  if(!reading||lines.Length==0)return;
  var words=Voice.Normalize(text).Split(' ',StringSplitOptions.RemoveEmptyEntries);
  var best=0;var next=lineIndex;
  for(int i=lineIndex;i<Math.Min(lines.Length,lineIndex+7);i++){
   var tokens=Voice.Normalize(lines[i]).Split(' ');
   int count=tokens.Intersect(words).Count();
   if(count<Math.Min(2,tokens.Length)||count<=best)continue;
   best=count;next=i+(words.Contains(tokens.Last())||count>=tokens.Length-1?1:0);
  }
  if(best>0&&next>lineIndex){lineIndex=Math.Min(lines.Length-1,next);ReadLine2();}
 }
 private void ReadLine2()
 {
  if(!readouts.TryGetValue("Суфлёр",out var t))return;
  t.Inlines.Clear();
  if(lines.Length==0){t.Text="Ожидаю сценарий…";return;}
  for(int i=Math.Max(0,lineIndex-1);i<=Math.Min(lines.Length-1,lineIndex+2);i++)
  {
   var run=new System.Windows.Documents.Run(lines[i]+"\n"){FontSize=i==lineIndex?24:16,FontWeight=i==lineIndex?FontWeights.Bold:FontWeights.Normal};
   run.Foreground=Paint23(i==lineIndex?"#FFFFFF":"soft");t.Inlines.Add(run);
  }
  var shift=new TranslateTransform();t.RenderTransform=shift;shift.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(14,0,TimeSpan.FromMilliseconds(240)));
 }
 private void StyleWidget(Window w,WidgetPrefs cfg){w.Opacity=cfg.Alpha;((Border)w.Content).LayoutTransform=new ScaleTransform(cfg.Zoom,cfg.Zoom);}
 private void CloseWidget(string key){if(floats.TryGetValue(key,out var w))w.Close();}
 private void UpdateDeckWindows(){if(floats.ContainsKey("Stream Deck")){CloseWidget("Stream Deck");Float("Stream Deck");}}
 readonly Dictionary<string,Action> widgetEffects=new();
 static (string symbol,int hue) WidgetLook(string name)=>name switch{
  "Суфлёр"=>("\uE720",0),"Музыка"=>("\uE8D6",4),"Текст песни"=>("\uE8D2",0),"Часы и погода"=>("\uE9BD",3),
  "Заметки"=>("\uE70B",5),"Таймер"=>("\uE916",2),"Система"=>("\uE950",1),"WASD"=>("\uE765",0),_=>("\uECAA",3)};
 private void Float(string key)
 {
  if(floats.ContainsKey(key)||!Studio.Widgets.TryGetValue(key,out var cfg))return;
  var w=Overlay();var stack=new StackPanel{Width=key=="Суфлёр"?440:300};
  var (symbol,hue)=WidgetLook(key);
  var glyph=Glyph23(symbol,hue,17);
  var title=Txt23(key.ToUpperInvariant(),11,Hues23[hue],true);title.Margin=new Thickness(9,0,0,0);
  var head=new DockPanel{Margin=new Thickness(2,2,2,11)};head.Children.Add(glyph);
  var wave23=new MusicWave{Width=55,Height=19,BarBrush=Paint23(Hues23[hue])};
  if(key is "Музыка" or "Текст песни"){DockPanel.SetDock(wave23,Dock.Right);head.Children.Add(wave23);}
  head.Children.Add(title);stack.Children.Add(head);
  var t=Txt23("",key is "Часы и погода" or "Таймер"?34:17,"#FFFFFF",true);
  t.Margin=new Thickness(2,1,2,6);t.TextWrapping=TextWrapping.Wrap;
  var image=new Image{Width=78,Height=78,Stretch=Stretch.UniformToFill,Clip=new RectangleGeometry(new Rect(0,0,78,78),15,15)};
  var skyFx=new Atmosphere{IsCard=true};
  var artist23=Txt23("",13,"soft");
  if(key=="Музыка"){
   var artBox=new Grid{Margin=new Thickness(0,0,13,0)};
   artBox.Children.Add(Glass23(Glyph23("\uE8D6",hue,33),hue,14));artBox.Children.Add(image);
   var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
   t.TextWrapping=TextWrapping.NoWrap;info.Children.Add(t);info.Children.Add(artist23);
   var row=new DockPanel();row.Children.Add(artBox);row.Children.Add(info);
   stack.Children.Add(row);
   var bar=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Margin=new Thickness(0,10,0,0)};
   foreach(var (label,cmd) in new[]{("\uE892","previous"),("\uE768","toggle"),("\uE893","next")}){
    var ico=Glyph23(label,hue,18);ico.HorizontalAlignment=HorizontalAlignment.Center;
    var b=Bare23(Glass23(ico,hue,9),()=>_=MediaControl(cmd));bar.Children.Add(b);
   }
   stack.Children.Add(bar);
   var progress=new Border{Height=4,Background=Paint23(Hues23[hue]),CornerRadius=new CornerRadius(2),RenderTransformOrigin=new Point(0,.5)};
   var scale=new ScaleTransform(0,1);progress.RenderTransform=scale;
   var progressTrack=new Border{Child=progress,Margin=new Thickness(3,10,3,1),CornerRadius=new CornerRadius(2),Background=Paint23("#30FFFFFF")};
   stack.Children.Insert(2,progressTrack);
   void MusicTick(){
    var length=BrowserBridgeActive?browserDuration:trackLength;
    var position=BrowserBridgeActive?browserPosition:trackPosition;
    double ratio=length.TotalSeconds>0?Math.Clamp(position.TotalSeconds/length.TotalSeconds,0,1):0;
    progressTrack.Visibility=length.TotalSeconds>0?Visibility.Visible:Visibility.Collapsed;
    scale.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(ratio,TimeSpan.FromMilliseconds(350)));
    if(image.Source!=(BrowserBridgeActive?browserArtwork:art??compactArt)){
     image.Source=BrowserBridgeActive?browserArtwork:art??compactArt;Arrive23(image);
    }
    artist23.Text=BrowserBridgeActive?browserArtist:artist;
    ((TextBlock)((Border)((Button)bar.Children[1]).Content).Child).Text=compactWave.Active?"\uE769":"\uE768";
   }
   widgetEffects[key]=MusicTick;
  }else if(key=="Часы и погода"){
   var icon=Txt23("",46,"#FFDA90");stack.Children.Add(Pair23(t,icon));stack.Children.Add(artist23);
   widgetEffects[key]=()=>{icon.Text=WeatherGlyph(weatherSky);skyFx.CardSky=weatherSky;artist23.Text=weatherTemperature+"   "+weather;};
  }else if(key=="WASD"){
   var row=new System.Windows.Controls.Primitives.UniformGrid{Columns=4};stack.Children.Add(row);
   foreach(char k in "WASD"){
    var label=Txt23(k.ToString(),21,"#FFFFFF",true);label.HorizontalAlignment=HorizontalAlignment.Center;
    row.Children.Add(Glass23(label,hue,10));}
   var keys=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(50)};
   keys.Tick+=(_,_)=>{int i=0;foreach(Border tile in row.Children){
    bool down=GetAsyncKeyState("WASD"[i++])<0;
    if(tile.Tag is bool old&&old==down)continue;
    tile.Tag=down;tile.Background=Paint23(down?"glow":"#26FFFFFF");
    tile.BeginAnimation(OpacityProperty,new DoubleAnimation(down?1:.76,TimeSpan.FromMilliseconds(95)));}};
   w.Closed+=(_,_)=>keys.Stop();keys.Start();
  }else if(key=="Система"){
   var data=new StackPanel();stack.Children.Add(data);string last="";
   widgetEffects[key]=()=>{if(machine==last)return;last=machine;data.Children.Clear();
    int i=0;foreach(string part in machine.Split("    ",StringSplitOptions.RemoveEmptyEntries)){
     var value=part.Replace("%","").Trim().Split(' ').Last();
     data.Children.Add(Txt23(part,14,"#FFFFFF",true));
     data.Children.Add(new RevealBar{Height=5,Margin=new Thickness(0,4,0,9),TrackBrush=Paint23("#22FFFFFF"),FillBrush=Paint23(Hues23[i++%6]),Fraction=double.TryParse(value,out var n)?Math.Clamp(n/100,0,1):0});
    }};
  }else if(key!="Stream Deck"||!Studio.Deck)stack.Children.Add(t);
  if(key is "Музыка" or "Текст песни"){
   var refresh=widgetEffects.GetValueOrDefault(key);
   widgetEffects[key]=()=>{wave23.Active=compactWave.Active;refresh?.Invoke();};
  }
  if(key=="Stream Deck" && Studio.Deck)stack.Children.Add(Tiles(floating:true));
  if(key=="Таймер"){
   var bar=new Border{Height=5,CornerRadius=new CornerRadius(3),RenderTransformOrigin=new Point(0,.5),Background=Paint23(Hues23[hue])};
   var scale=new ScaleTransform();bar.RenderTransform=scale;
   stack.Children.Add(new Border{Child=bar,Background=Paint23("#25FFFFFF"),Margin=new Thickness(2,4,2,12)});
   var run=Chip("",()=>{if(alarmRinging)StopTimerAlarm();else if(timer.IsRunning)timer.Stop();else if(timerSet)timer.Start();else StartTimer(Math.Max(1,(int)timerLength.TotalSeconds));WidgetTick();});
   stack.Children.Add(Pair23(run,Chip("Настроить",()=>{showStopwatch=false;Reveal();Navigate("Время");})));
   widgetEffects[key]=()=>{
    run.Content=alarmRinging?"Выключить сигнал":timer.IsRunning?"Ⅱ    Пауза":timerSet?"▶    Продолжить":"▶    Старт";
    scale.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(Remaining.TotalSeconds/Math.Max(1,timerLength.TotalSeconds),TimeSpan.FromMilliseconds(420)));
   };
  }
  if(key=="Заметки"){t.LineHeight=25;t.Margin=new Thickness(6,6,6,12);}
  if(key=="Заметки")stack.Children.Add(Chip("Редактировать",()=>{Reveal();Navigate("Заметки");}));
  var layers23=new Grid();if(key=="Часы и погода")layers23.Children.Add(skyFx);
  layers23.Children.Add(stack);var card=Glass23(layers23,hue,17);Arrive23(stack);card.Margin=new Thickness(0);w.Content=card;StyleWidget(w,cfg);
  w.Left=cfg.X;w.Top=cfg.Y;
  w.MouseLeftButtonDown+=(_,e)=>{if(e.ButtonState==MouseButtonState.Pressed){w.DragMove();cfg.X=w.Left;cfg.Y=w.Top;Save();}};
  w.MouseWheel+=(_,e)=>{if(key=="Суфлёр"&&lines.Length>0){lineIndex=Math.Clamp(lineIndex-Math.Sign(e.Delta),0,lines.Length-1);ReadLine2();}};
  w.Closed+=(_,_)=>{widgetEffects.Remove(key);floats.Remove(key);readouts.Remove(key);if(key=="Суфлёр")StopReading();if(!closing){cfg.On=false;Save();}};
  var handle=new WindowInteropHelper(w).EnsureHandle();
  if(cfg.Private && (!OperatingSystem.IsWindowsVersionAtLeast(10,0,19041)||!SetWindowDisplayAffinity(handle,17))){
    w.Close();Toast2("Windows не смогла скрыть виджет. Показ отменён.");return;}
  floats[key]=w;readouts[key]=t;cfg.On=true;
  if(key=="Суфлёр")ReadLine2();WidgetTick();w.Show();Save();
 }
 private void WidgetTick()
 {
  foreach(var (key,t) in readouts){
   if(key=="Суфлёр")continue;
   widgetEffects.GetValueOrDefault(key)?.Invoke();
   var value=key switch{
    "Музыка"=>string.IsNullOrEmpty(MediaTitle)?"Пока тихо":MediaTitle,
    "Текст песни"=>At<TextBlock>(pill,"Sung").Text is {Length:>0} l?l:"Включи текст песни в обзоре",
    "Часы и погода"=>DateTime.Now.ToString("HH:mm:ss"),
    "Система"=>machine,
    "WASD"=>string.Join("    ","WASD".Select(k=>GetAsyncKeyState(k)<0?"【"+k+"】":k.ToString())),
    "Заметки"=>settings.Notes.FirstOrDefault(n=>n.Id==selectedNote)?.Text is string note?note:settings.Notes.FirstOrDefault()?.Text??"Нет заметок",
    "Таймер"=>Format(Remaining),
    _=>Studio.Deck?"Stream Deck":"Включи Stream Deck в параметрах"};
   if(t.Text!=value){t.Text=value;if(key is "Текст песни" or "Музыка" or "Заметки")Arrive23(t);}
   t.MaxHeight=265;t.TextTrimming=TextTrimming.CharacterEllipsis;
  }
 }
}
