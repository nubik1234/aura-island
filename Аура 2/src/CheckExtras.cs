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
internal sealed partial class Island
{
 [DllImport("user32.dll")]private static extern bool GetWindowDisplayAffinity(IntPtr h,out uint mode);
 internal async Task CheckExtras(string folder)
 {
  using var log=new StreamWriter(Path.Combine(folder,"Проверки.txt")){AutoFlush=true};
  void Check(bool success,string label){log.WriteLine(label+" "+success);if(!success)throw new InvalidOperationException(label);}
  if(Path.GetFileName(folder) is "Клавиши" or "NumPad"){
    bool num=Path.GetFileName(folder)=="NumPad";
    var field=new TextBox{Text="Поле ввода",Margin=new Thickness(10)};
    var action=SearchActions().First(a=>a.Label=="Заметки");Studio.Deck=true;
    var binding=new DeckKey(num?101:113,0,action.Label,action.Keywords);Studio.Keys.Add(binding);registered.Add(193,binding);
    var h=new WindowInteropHelper(this).Handle;
    if(num){WatchPad23();Check(padHook!=IntPtr.Zero,"NumPad");}else if(!Desktop.RegisterHotKey(h,193,0x4000,113))Check(Desktop.RegisterHotKey(h,193,0x4000,115),"F4");else Check(true,"F2");
    var btn=new Button{Content="Фокус для проверки",Margin=new Thickness(10)};
    var test=new Window{Title="Аура • Проверка клавиш",Width=350,Height=170,Topmost=true,WindowStartupLocation=WindowStartupLocation.CenterScreen,Content=new StackPanel{Children={field,btn}}};
    test.Show();test.Activate();field.Focus();
    btn.Click+=(_,_)=>btn.Focus();
    field.TextChanged+=(_,_)=>log.WriteLine("Введена цифра "+field.Text.Contains("5"));
    var before=screen;
    for(int i=0;i<420&&test.IsVisible&&screen==before;i++)await Task.Delay(200);
    Desktop.UnregisterHotKey(h,193);test.Close();Check(screen=="Заметки","Открыты заметки");return;
  }
  if(Path.GetFileName(folder)=="Discord"){
   var card=await Task.Run(()=>PollDiscord23());
   log.WriteLine($"Канал {card.Connected}, название {card.Status.Contains(" / ")}, управление микрофоном {card.Muted.HasValue}");return;
  }
  var mute=new Button{Content="Заглушить"};
  mute.Click+=(_,_)=>mute.Content=mute.Content.ToString()=="Заглушить"?"Снять заглушение":"Заглушить";
  var mock=new Window{ShowActivated=false,ShowInTaskbar=false,Opacity=0,Width=305,Height=180,
    Content=new StackPanel{Children={new Button{Content="О голосовом звонке Голосовая связь подключена"},
     new Button{Content="Канал / Сервер"},mute,new Button{Content="Больше настроек микрофона"}}}};
  mock.Show();var mh=new WindowInteropHelper(mock).Handle;
  try{
   foreach(bool state in new[]{false,true}){
    var old=await Task.Run(()=>ReadVoiceWindow23(mh,state));
    await Task.Delay(150);
    var after=await Task.Run(()=>ReadVoiceWindow23(mh));
    Check(old.Muted==state&&after.Muted==!state&&after.Status=="Канал / Сервер","Кнопка тестового канала · "+(state?"включить":"отключить"));
   }
  }finally{mock.Close();}
  settings.Theme=6;ApplyTheme();settings.WinterMode=false;
  Studio.Deck=true;Studio.Discord=true;
  var voiceCard=ParseVoice23(new[]{"Голос подключён","Стрим / Друзья"});
  Check(voiceCard.Connected&&voiceCard.Status=="Стрим / Друзья"&&IsMuted23("Unmute")==true&&IsMuted23("Выключить микрофон")==false,"Канал и состояние Discord на тестовых подписях");
  inCall=true;discordMuted=true;callState=voiceCard.Status;
  foreach(var name in new[]{"Время","Снимки","Заметки","Фокус"}){
   var a=SearchActions().First(x=>x.Label==name);
   Studio.Keys.Add(new(112+Studio.Keys.Count,0,a.Label,a.Keywords));}
  Studio.InitializedKeys=true;
  var restored=System.Text.Json.JsonSerializer.Deserialize<StudioPrefs>(System.Text.Json.JsonSerializer.Serialize(Studio));
  Check(restored!=null&&restored.Keys.SequenceEqual(Studio.Keys),"Сохранение клавиш");
  for(int j=0;j<35;j++)StretchAt23(compactWidth*.5,0);
  Check(Width>compactWidth+20&&Math.Abs(Width-compactWidth-2*pull.X)<1,"Растяжение правого края");
  for(int j=0;j<50;j++)StretchAt23(900,600);
  Check(Math.Abs(Width-compactWidth)<1,"Возврат к обычной ширине");ResetPull();
  SetOpen(true);await Task.Delay(500);Navigate("Обзор");UpdateBadge();
  async Task Shot(string title){await Task.Delay(750);UpdateLayout();StudioShot(frame2,folder,title);}
  await Shot("Главная");
  Navigate("Параметры");
  var tabs=(WrapPanel)((StackPanel)page.Content).Children[1];
  foreach(int i in new[]{4,5,6,7,8,9,10,0}){var b=(Button)tabs.Children[i];b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Shot(b.Content.ToString()!);}
  var swatch=Glass23(new Grid());var tint=Txt23("A",14,"accent0");
  var colors=new HashSet<Color>();
  for(int index=0;index<12;index++){
    SetTheme(index);
    colors.Add(((LinearGradientBrush)swatch.Background).GradientStops[0].Color);
    if(((SolidColorBrush)tint.Foreground).Color!=((SolidColorBrush)Resources["ThemeAccent"]).Color)throw new InvalidOperationException("theme");
  }
  Check(colors.Count==12,"Темы на открытых карточках");SetTheme(6);
  var keysBefore=Studio.Keys.ToArray();Studio.Keys.Clear();Studio.InitializedKeys=false;Navigate("Обзор");
  Check(Studio.Keys.Count==4&&Studio.Keys.All(x=>x.Code==0),"Четыре готовые плитки");
  Studio.Keys.Clear();Studio.Keys.AddRange(keysBefore);
  var note=AddJournalNote("План эфира","Открываем эфир");Navigate("Заметки");
  var box=At<RichTextBox>((FrameworkElement)page.Content,"Note");box.SelectAll();
  box.Selection.ApplyPropertyValue(FontWeightProperty,FontWeights.Bold);
  Check(note.Rich.Length>0,"RTF");
  Navigate("Обзор");Navigate("Заметки");
  box=At<RichTextBox>((FrameworkElement)page.Content,"Note");
  Check(new System.Windows.Documents.TextRange(box.Document.ContentStart,box.Document.ContentEnd).Text.Contains("эфир"),"Загрузка");
  await Shot("Заметки");
  for(int j=1;j<7;j++){
    var d=new Day{Tracks=7+j,Screenshots=j};d.Apps["explorer"]=new[]{0,6150,16470,8690,20980,11280,6720}[j];
    settings.Days[DateTime.Today.AddDays(-j).ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture)]=d;
  }
  settings.Today.Tracks=19;settings.Today.Screenshots=5;settings.Today.FocusSeconds=1200;settings.Today.TrackPlays["Демо"]=3;
  settings.AppPaths["explorer"]=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
  settings.AppPaths["Аура"]=Environment.ProcessPath!;
  settings.Today.Apps["Аура"]=3520;settings.Today.Apps["explorer"]=7450;settings.Today.Apps["Code"]=1935;
  Navigate("Итоги");At<Button>((FrameworkElement)At<ContentControl>((FrameworkElement)page.Content,"Report").Content,"Begin").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  await Task.Delay(600);await Shot("День");ShowWeeklyReport();await Task.Delay(990);await Shot("Неделя");
  Check(inlineTool.Content is Border,"Встроенный отчёт");
  Navigate("Обзор");Check(inlineTool.Content==null,"Возврат из отчёта");
  script="Сегодня мы начинаем эфир\nВсем привет друзья\nОбсудим новые функции";PrepareScript();reading=true;Advance("сегодня мы начинаем эфир");Check(lineIndex==1,"Суфлёр");
  Studio.Widgets["Суфлёр"]=new(){Private=true};Float("Суфлёр");
  Check(floats.TryGetValue("Суфлёр",out var prompt)&&GetWindowDisplayAffinity(new WindowInteropHelper(prompt).Handle,out var mode)&&mode==17,"Защита захвата");
  CloseWidget("Суфлёр");Check(!reading,"Остановка");
  foreach(string key in new[]{"Музыка","Часы и погода","Таймер","Система","WASD","Stream Deck","Заметки","Текст песни"}){
   Studio.Widgets[key]=new(){X=70,Y=150};machine="ЦП   32%    ОЗУ   58%    GPU 3D   24%";weatherSky=Sky.Snow;weatherTemperature="−3°";weather="Москва · снег";
   Float(key);await Task.Delay(580);
   var tile=(FrameworkElement)floats[key].Content;StudioShot(tile,folder,"Виджет "+key);CloseWidget(key);
  }
  RecordLoad("20 %","32%","—");RecordLoad("40 %","48%","10%");
  Check(AverageLoad().Contains("ЦП 30%")&&AverageLoad().Contains("ОЗУ 40%"),"Средняя нагрузка");
  game=Process.GetCurrentProcess();gameName="Проверка";started=DateTime.Now.AddMinutes(-3);
  samples2.AddRange(new[]{60d,80d});EndSession();
  Check(Studio.Sessions.First().Contains("70 средний")&&Studio.Sessions.First().Contains("60 мин."),"Итоги сессии по тестовым замерам");
  var handle=new WindowInteropHelper(this).Handle;
  bool bound=Desktop.RegisterHotKey(handle,199,0x4003,0x87);
  if(bound)Desktop.UnregisterHotKey(handle,199);
  Check(bound,"Регистрация Ctrl + Alt + F24");
  Check(Studio.Keys.All(k=>SearchActions().Any(a=>a.Label==k.Action)),"Плитки");
 }
}
