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
  if(Path.GetFileName(folder)=="Журнал"){
    settings.Name="Пумба";settings.Theme=6;ApplyTheme();settings.WinterMode=false;
    SetOpen(true);await Task.Delay(500);
    void Say(string q)=>Hear("пумба "+q);
    Say("напомни мне завтра в 15:00 сделать уроки");
    Check(settings.Reminders.Any(x=>x.Text=="сделать уроки"&&x.Due.LocalDateTime==DateTime.Today.AddDays(1).AddHours(15)),"Напоминание");
    Check(RelativeReminder("напомни завтра в пятнадцать тридцать сделать уроки")?.Due.LocalDateTime==DateTime.Today.AddDays(1).AddHours(15.5),"Время словами");
    Check(RelativeReminder("напомни завтра в 25 61 ошибку")==null,"Неверное время");
    Say("создай заметку покупки");
    var note25=settings.Notes.First();
    Check(note25.Title=="покупки","Новая заметка");
    Say("добавь в заметку покупки молоко");
    Check(note25.Text.EndsWith("молоко") && note25.Rich.Length>0,"Дополнение заметки");
    Say("добавь задачу сделать презентацию до пятницы");
    var task=settings.Todos.First();
    Check(task.Text=="сделать презентацию"&&task.Deadline?.LocalDateTime.DayOfWeek==DayOfWeek.Friday,"Задача со сроком");
    var copy=System.Text.Json.JsonSerializer.Deserialize<Todo>(System.Text.Json.JsonSerializer.Serialize(task));
    Check(copy?.Deadline==task.Deadline,"Сохранение срока");
    AddTodo("Подготовить иллюстрации",DateTimeOffset.Now.AddMinutes(-60));
    AddTodo("Отправить макет",DateTimeOffset.Now.AddHours(2));
    AddTodo("Выбрать тему проекта");
    journalTab=1;Navigate("Заметки");await Task.Delay(400);
    var root=(FrameworkElement)page.Content;
    var list25=At<ItemsControl>(root,"TodoList");
    var rows=list25.Items.Cast<TodoRow>().ToArray();
    Check(rows[1].Urgency==1 && rows[2].Urgency==2,"Подсветка сроков");
    rows[0].Done=true;await Task.Delay(420);
    StudioShot(frame2,folder,"Дела");
    Check(settings.Todos.First().Done,"Выполнение");
    rows[0].Done=false;
    At<Button>(root,"NotesTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    var editor=At<RichTextBox>(root,"Note");
    editor.CaretPosition=editor.Document.ContentStart.GetInsertionPosition(System.Windows.Documents.LogicalDirection.Forward);
    var toggle=At<WrapPanel>(root,"EditTools").Children.OfType<Button>().Last();
    toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    Check(note25.Text.StartsWith("☐"),"Флажок");
    await Task.Delay(350);
    var firstChar=editor.Document.ContentStart.GetInsertionPosition(System.Windows.Documents.LogicalDirection.Forward);
    var bounds=firstChar.GetCharacterRect(System.Windows.Documents.LogicalDirection.Forward);
    var point=new Point(bounds.X+5,bounds.Y+bounds.Height/2);
    Check(ToggleNoteAt(editor,point)&&note25.Text.StartsWith("☑"),"Клик по квадрату");
    Check(ToggleNoteAt(editor,point)&&note25.Text.StartsWith("☐"),"Повторный клик");
    editor.CaretPosition=editor.Document.ContentStart.GetInsertionPosition(System.Windows.Documents.LogicalDirection.Forward);
    toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    Check(!note25.Text.Contains("☐") && note25.Text.Contains("молоко"),"Удаление флажка");
    editor.SelectAll();editor.Selection.ApplyPropertyValue(FontWeightProperty,FontWeights.Bold);
    Say("запиши в заметку покупки яблоки");
    var richCheck=new RichTextBox();
    LoadRich(richCheck,note25);
    var start=richCheck.Document.ContentStart.GetInsertionPosition(System.Windows.Documents.LogicalDirection.Forward);
    Check(note25.Text.Contains("молоко") && note25.Text.EndsWith("яблоки") &&
        new System.Windows.Documents.TextRange(start,start.GetPositionAtOffset(1)!).GetPropertyValue(FontWeightProperty).Equals(FontWeights.Bold),"Форматирование при дополнении");
    settings.AssistantModes.Add(new AssistantMode("Учёба","Браузер",true));
    settings.AssistantModes.Add(new AssistantMode("Вечер","Музыка",false));
    Navigate("Параметры");
    var menu=(WrapPanel)((StackPanel)page.Content).Children[1];
    ((Button)menu.Children[2]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(550);
    StudioShot(frame2,folder,"Инструменты");
    var holder=At<StackPanel>((FrameworkElement)page.Content,"AssistantCustomization");
    holder.Children.OfType<TextBox>().First(b=>b.MaxLength==60).BringIntoView();await Task.Delay(400);
    StudioShot(frame2,folder,"Режимы");
    void CaptureDialog(string name){
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(700)};
        timer.Tick+=(_,_)=>{
            timer.Stop();
            var dialog=Application.Current.Windows.OfType<Window>().First(w=>w!=this && w.IsVisible && w.Title is "Срок выполнения" or "Обновление Ауры");
            StudioShot((FrameworkElement)dialog.Content,folder,name);dialog.Close();
        };
        timer.Start();
    }
    CaptureDialog("Срок");ChooseDeadline(null,_=>{});
    CaptureDialog("Обновление");ShowUpdate("Аура 2.5.0","Сроки для дел, интерактивные флажки и новые голосовые команды.",new ReleaseUpdate(new Version(2,5,0),new Uri("https://example.invalid"),"",340000000,""));
    settings.WinterMode=true;settings.PerformanceProfile=1;Refresh();await Task.Delay(400);
    StudioShot(frame2,folder,"Снег");
    Check(Panel.GetZIndex(atmosphere)>0 && atmosphere.IsVisible,"Зимняя анимация");
    StudioShot(atmosphere,folder,"Снежинки 1");
    await Task.Delay(350);
    StudioShot(atmosphere,folder,"Снежинки 2");
    Check(!File.ReadAllBytes(Path.Combine(folder,"Снежинки 1.png")).SequenceEqual(File.ReadAllBytes(Path.Combine(folder,"Снежинки 2.png"))),"Движение снега");
    ShowTextTool("Перевод","Вставь текст в поле выше.");
    Check(inlineTool.IsVisible && textToolResult!=null,"Ручной ввод перевода");
    return;
  }
  if(Path.GetFileName(folder)=="Перевод"){
    using var timeout=new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(150));
    var result=await localAnswers.Ask("The train arrives at the station at noon.", "Аура",timeout.Token,modelFolder:Environment.GetEnvironmentVariable("AURA_TEST_MODEL"),translate:true);
    log.WriteLine(result);Check(result.Contains("поезд",StringComparison.OrdinalIgnoreCase),"Локальный перевод");
    return;
  }
  if(Path.GetFileName(folder)=="Поиск"){
    Check(!MatchesSubject("фотосинтез","Что такое индивидуальная образовательная траектория") &&
      MatchesSubject("фотосинтез","Процесс фотосинтеза"),"Совпадение темы");
    settings.Name="Пумба";
    async Task Probe(string q,string expected){
      Hear(settings.Name+" "+q);
      for(int wait=0;voiceBusy && wait<300;wait++)await Task.Delay(100);
      await Task.Delay(140);
      var text=assistantPopup?.Message??"";
      log.WriteLine(text);
      var reply=text.Split("\n\n",2).Last();
      Check(reply.Contains(expected),q);
    }
    await Probe("Что такое гипербола в литературе","преувеличение");
    await Probe("Сколько раз в неделю нужно кормить кота","7–14");
    await Probe("Расскажи мне самый смешной анекдот за две тысячи двадцать пятый год","шутка");
    settings.WebSearch=false;
    await Probe("найди в интернете марс","выключен");
    settings.WebSearch=true;
    settings.Name="Моисей";
    await Probe("какая сегодня погода в новосибирске","Новосибирск");
    await Probe("найди в интернете что такое фотосинтез","Открыть · ru.wikipedia.org");
    settings.AutoSearch=true;
    await Probe("что такое фотосинтез","Википедия");
    await Probe("найди в интернете microsoft windows","Фрагмент из поиска");
    return;
  }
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
  foreach(int i in new[]{1,4,5,6,7,8,9,10,0}){var b=(Button)tabs.Children[i];b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Shot(b.Content.ToString()!);}
  var swatch=Glass23(new Grid());var tint=Txt23("A",14,"accent0");
  var colors=new HashSet<Color>();
  for(int index=0;index<12;index++){
    SetTheme(index);
    if(iconTint.Color!=((SolidColorBrush)Resources["ThemeAccent"]).Color || iconFinish.IsFrozen)throw new InvalidOperationException("icons");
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
