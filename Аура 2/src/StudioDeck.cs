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
internal sealed record DeckKey(int Code,int Mods,string Action,string Kind);
internal sealed class StudioPrefs
{
 public bool InitializedKeys{get;set;} public bool Deck{get;set;} public bool Magnet{get;set;} public double Strength{get;set;}=12;
 public bool Discord{get;set;} public bool HideInGame{get;set;}=true; public bool Games{get;set;} public string ExtraGames{get;set;}="";
 public List<DeckKey> Keys{get;set;}=new();
 public Dictionary<string,WidgetPrefs> Widgets{get;set;}=new();
 public List<string> Sessions{get;set;}=new();
}
internal sealed partial class Island
{
 private StudioPrefs Studio=>settings.Extras;
 private readonly Dictionary<int,DeckKey> registered=new();
 private readonly TranslateTransform pull=new();
 private readonly DispatcherTimer attraction=new(){Interval=TimeSpan.FromMilliseconds(32)};
 private Button Chip(string label,Action run)
 {
  var b=new Button{Content=label,Margin=new Thickness(3),Padding=new Thickness(11,7,11,7)};
  b.Click+=(_,_)=>run();return b;
 }
 private TextBlock Caption2(string label,int size=14)
 {
  var t=new TextBlock{Text=label,FontSize=size,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5,5,5,7)};
  t.SetResourceReference(TextBlock.ForegroundProperty,"ThemeInk");return t;
 }
 private CheckBox Switch2(string label,bool value,Action<bool> apply)
 {
  var c=new CheckBox{Content=label,IsChecked=value};
  c.Click+=(_,_)=>{apply(c.IsChecked==true);Save();};return c;
 }
 private Border Board(FrameworkElement child)=>new(){Style=(Style)FindResource("StudioCard"),Child=child};
 double stretchX,stretchY,vx,vy;
 private void ResetPull(){
  stretchX=stretchY=vx=vy=pull.X=pull.Y=0;
  if(!opened&&!transitioning){Width=compactWidth;Height=FoldedHeight;}Position();
 }
 private void Stretch23(){
  if(!IsVisible||opened||transitioning)return;
  var area=IslandWorkArea();
  var p=PointFromScreen(new Point(System.Windows.Forms.Cursor.Position.X,System.Windows.Forms.Cursor.Position.Y));
  var dx=p.X+Left-area.Left-area.Width/2;
  var dy=p.Y+Top-area.Top-12-FoldedHeight/2;
  StretchAt23(dx,dy);
 }
 private void StretchAt23(double dx,double dy){
  double rx=Math.Max(0,Math.Abs(dx)-compactWidth/2),ry=Math.Max(0,Math.Abs(dy)-FoldedHeight/2);
  double proximity=Math.Max(0,1-Math.Sqrt(rx*rx+ry*ry)/175);
  double gain=Studio.Strength*proximity*proximity*(3-2*proximity);
  double x=Math.Clamp(dx/(compactWidth*.5),-1,1)*gain*3,y=Math.Clamp(dy/47,-.45,1)*gain;
  vx=(vx+(x-stretchX)*.27)*.68;vy=(vy+(y-stretchY)*.27)*.68;
  if(Math.Abs(vx)+Math.Abs(vy)+Math.Abs(stretchX-x)+Math.Abs(stretchY-y)<.09){
   if(stretchX==x&&stretchY==y)return;stretchX=x;stretchY=y;vx=vy=0;
  }else{stretchX+=vx;stretchY+=vy;}
  pull.X=stretchX*.5;pull.Y=Math.Min(0,stretchY);
  Width=compactWidth+Math.Abs(stretchX);Height=FoldedHeight+Math.Abs(stretchY);
  Position();
 }
 private void StartExtras()
 {
  DeckDefaults();var issue=RegisterDeck();if(issue.Length>0)Toast2(issue);
  if(Studio.Widgets.TryGetValue("Суфлёр",out var prompt))prompt.On=false;

  CheckCall();
  foreach(var pair in Studio.Widgets.Where(p=>p.Value.On && p.Key!="Суфлёр").ToArray())Float(pair.Key);
 }
 private string RegisterDeck()
 {
  if(verify)return "";
  var h=new WindowInteropHelper(this).Handle;
  var desired=Studio.Deck?Studio.Keys.Where(k=>k.Code!=0&&!IsPad23(k.Code)).ToArray():Array.Empty<DeckKey>();
  foreach(var pair in registered.Where(pair=>!desired.Contains(pair.Value)).ToArray()){
    Desktop.UnregisterHotKey(h,pair.Key);registered.Remove(pair.Key);
  }
  var failed=new List<string>();
  foreach(var k in desired.Where(k=>!registered.ContainsValue(k))){
   var id=100;while(registered.ContainsKey(id))id++;
   if(Desktop.RegisterHotKey(h,id,(uint)(k.Mods|0x4000),(uint)k.Code))registered.Add(id,k);else failed.Add(KeyTitle(k));}
  WatchPad23();if(Studio.Deck&&padKeys23.Length>0&&padHook==IntPtr.Zero)return "Windows не подключила NumPad";
  return failed.Count>0?"Сочетание занято — "+string.Join(", ",failed):"";
 }
 static bool IsPad23(int code)=>code is >=96 and <=111;
 static string KeyName23(int code)=>code switch{
  >=96 and <=105=>"Num "+(code-96),106=>"Num ×",107=>"Num +",109=>"Num −",110=>"Num .",111=>"Num ÷",_=>KeyInterop.KeyFromVirtualKey(code).ToString()};
 // NumPad shortcuts observe the configured pad buttons without swallowing input in editors.
 delegate IntPtr PadHandler(int code,IntPtr message,IntPtr data);
 [DllImport("user32.dll",SetLastError=true)]static extern IntPtr SetWindowsHookExW(int kind,PadHandler handler,IntPtr module,uint thread);
 [DllImport("user32.dll")]static extern bool UnhookWindowsHookEx(IntPtr handle);
 [DllImport("user32.dll")]static extern IntPtr CallNextHookEx(IntPtr handle,int code,IntPtr message,IntPtr data);
 [DllImport("kernel32.dll")]static extern IntPtr GetModuleHandleW(IntPtr name);
 PadHandler? padCallback;
 IntPtr padHook;
 readonly HashSet<int> held23=new();
 DeckKey[] padKeys23=Array.Empty<DeckKey>();
 void StopPad23(){
  if(padHook!=IntPtr.Zero)UnhookWindowsHookEx(padHook);
  padHook=IntPtr.Zero;held23.Clear();
 }
 void WatchPad23(){
  padKeys23=Studio.Keys.Where(k=>IsPad23(k.Code)).ToArray();
  if(!Studio.Deck||padKeys23.Length==0){StopPad23();return;}
  if(padHook!=IntPtr.Zero)return;
  padCallback=OnPad23;
  padHook=SetWindowsHookExW(13,padCallback,GetModuleHandleW(IntPtr.Zero),0);
 }
 IntPtr OnPad23(int code,IntPtr message,IntPtr data){
  if(code==0&&!closing){
   int vk=Marshal.ReadInt32(data);
   if(IsPad23(vk)){
    if(message.ToInt32() is 0x101 or 0x105)held23.Remove(vk);
    else if(!capturingDeck23&&held23.Add(vk)){
     var binding=padKeys23.FirstOrDefault(x=>x.Code==vk&&x.Mods==(int)Keyboard.Modifiers);
     if(binding!=null)Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>DeckPress(binding)));
    }
   }
  }
  return CallNextHookEx(padHook,code,message,data);
 }
 private static string KeyTitle(DeckKey k)=>k.Code==0?"По клику":((k.Mods==0)?"":((ModifierKeys)k.Mods)+" + ")+KeyName23(k.Code);
 private void DeckDefaults(){
  if(Studio.InitializedKeys)return;
  Studio.InitializedKeys=true;
  if(Studio.Keys.Count==0)
   foreach(var label in new[]{"Пауза / продолжить","Следующий трек","Снимок всего экрана","Время"}){
    var a=SearchActions().First(x=>x.Label==label);
    Studio.Keys.Add(new(0,0,a.Label,a.Keywords));
   }
 }
 [StructLayout(LayoutKind.Sequential)] struct Focus23{
   public int size,flags;public IntPtr active,focus,capture,menu,move,caret;public int l,t,r,b;
 }
 [DllImport("user32.dll")]static extern bool GetGUIThreadInfo(uint id,ref Focus23 state);
 static bool CanPlay23(UI.AutomationElement? el){
  if(el==null||el.Current.IsPassword)return false;
  var type=el.Current.ControlType;
  if(type==UI.ControlType.Edit||type==UI.ControlType.ComboBox)return false;
  if(type==UI.ControlType.Custom&&el.TryGetCurrentPattern(UI.ValuePattern.Pattern,out var value)&&value is UI.ValuePattern v&&!v.Current.IsReadOnly)return false;
  if(type==UI.ControlType.Document){
   if(!el.TryGetCurrentPattern(UI.TextPattern.Pattern,out var tp))return false;
   var read=((UI.TextPattern)tp).DocumentRange.GetAttributeValue(UI.TextPattern.IsReadOnlyAttribute);
   return read is true;
  }
  return true;
 }
 bool capturingDeck23;
 static bool HasCaret23(Focus23 state)=>state.caret!=IntPtr.Zero&&state.b>state.t;
 private async void DeckPress(DeckKey k){
  if(!Studio.Deck||capturingDeck23||closing)return;
  var target=GetForegroundWindow();if(target==IntPtr.Zero)return;
  var state=new Focus23{size=Marshal.SizeOf<Focus23>()};
  if(GetGUIThreadInfo(0,ref state)&&HasCaret23(state))return;
  try{
   var safe=await Task.Run(()=>{
    for(int i=0;i<3;i++){
     try{
      var el=UI.AutomationElement.FocusedElement;
      if(el!=null)return CanPlay23(el);
     }catch(UI.ElementNotAvailableException){}
     System.Threading.Thread.Sleep(35);
    }
    return false;
   }).WaitAsync(TimeSpan.FromMilliseconds(1700));
   if(!safe||target!=GetForegroundWindow()||!Studio.Deck||closing||capturingDeck23||!Studio.Keys.Contains(k))return;
   var check=new Focus23{size=Marshal.SizeOf<Focus23>()};
   if(GetGUIThreadInfo(0,ref check)&&!HasCaret23(check)&&(state.focus==IntPtr.Zero||check.focus==state.focus))InvokeDeckKey(k);
  }catch(Exception){Toast2("Не удалось проверить поле ввода. Нажми плитку в обзоре.");}
 }
 private void InvokeDeckKey(DeckKey k)
 {
  var action=SearchActions().FirstOrDefault(a=>a.Label==k.Action&&a.Keywords==k.Kind);
  if(action==null){Toast2("Действие больше недоступно");return;}
  try{action.Run();Toast2("▶   "+action.Label);}catch(Exception){Toast2("Не удалось выполнить действие");}
 }
 private Window? toast2;
 private void Toast2(string text,int duration=2400)
 {
  if(verify||closing)return;
  toast2?.Close();
  var w=Overlay();toast2=w;w.MaxWidth=420;
  var caption=Txt23(text,15,"#FFFFFF",true);caption.TextWrapping=TextWrapping.Wrap;
  w.Content=Glass23(caption,text.Contains("FPS")?1:0);w.IsHitTestVisible=false;
  w.Show();w.Left=Left+(ActualWidth-w.ActualWidth)/2;w.Top=Top+ActualHeight+2;
  var slide=new TranslateTransform();((Border)w.Content).RenderTransform=slide;
  slide.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(-12,0,TimeSpan.FromMilliseconds(250)){EasingFunction=new BackEase()});
  var fade=new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(350)){BeginTime=TimeSpan.FromMilliseconds(duration)};
  fade.Completed+=(_,_)=>{if(w.IsVisible)w.Close();};w.BeginAnimation(OpacityProperty,fade);
 }
 static string DeckGlyph(string title)=>title switch{
  "Время"=>"\uE916","Фокус"=>"\uE708","Заметки"=>"\uE70B","Пауза / продолжить"=>"\uE768","Следующий трек"=>"\uE893","Предыдущий трек"=>"\uE892","Микрофон связи Windows"=>"\uE720",
  _ when title.Contains("Сним")=>"\uE722",_ when title.Contains("Итоги")=>"\uE9D2",_=>"\uECAA"};
 private Panel Tiles(Action<DeckKey>? edit=null,bool floating=false){
  var row=new System.Windows.Controls.Primitives.UniformGrid{Columns=floating?2:4};int i=0;
  foreach(var k in Studio.Keys){
   var hue=i++%6;var inside=new StackPanel();
   var key=Txt23(KeyTitle(k),11,Hues23[hue],true);key.MaxWidth=87;
   inside.Children.Add(Pair23(Glyph23(DeckGlyph(k.Action),hue,18),key));
   var label=Txt23(k.Action switch{"Пауза / продолжить"=>"Пуск / пауза","Снимок всего экрана"=>"Скриншот",_=>k.Action},13,"#FFFFFF",true);
   label.Margin=new Thickness(0,8,0,0);inside.Children.Add(label);
   var tile=Glass23(inside,hue,12);Arrive23(tile,Math.Min(6,i)*45);
   var b=Bare23(tile,()=>{if(edit!=null)edit(k);else InvokeDeckKey(k);});
   b.ToolTip=k.Action+" · "+(edit==null?"Выполнить":"Изменить");row.Children.Add(b);
  }return row;
 }
 private Border DeckSettings(){
  DeckDefaults();
  var p=new StackPanel();
  var msg=Caption2("",13);var host=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
  var editor=new StackPanel();var list=SearchActions().ToArray();
  void Draw(){
   msg.Text=RegisterDeck();
   if(msg.Text.Length==0)msg.Text=Studio.Deck?"Нажми плитку здесь для настройки. В обзоре она запускает действие.":"Включи панель для запуска действий из обзора и с клавиатуры.";
   host.Content=Tiles(k=>Edit(k));UpdateDeckWindows();
  }
  void Edit(DeckKey? old){
   editor.Children.Clear();
   var actions=new ComboBox{ItemsSource=list,SelectedIndex=Math.Max(0,Array.FindIndex(list,x=>x.Label==old?.Action&&x.Keywords==old.Kind))};
   int code=old?.Code??0,mods=old?.Mods??0;
   var key=Chip(code==0?"＋  Назначить клавишу":KeyTitle(old!),()=>{});
   var tip=Caption2("Нажми F1–F24, клавишу NumPad или сочетание с Ctrl или Alt. Для цифр включи Num Lock.",13);
   bool waiting=false;
   key.Click+=(_,_)=>{key.Focus();waiting=capturingDeck23=true;key.Content="Жду нажатия…";};
   void Reset(){waiting=capturingDeck23=false;key.Content=code==0?"＋  Назначить клавишу":KeyTitle(new(code,mods,"",""));}
   key.Unloaded+=(_,_)=>capturingDeck23=false;
   key.LostKeyboardFocus+=(_,_)=>Reset();
   key.PreviewKeyDown+=(_,e)=>{
    if(!waiting)return;e.Handled=true;
    var k=e.Key==Key.System?e.SystemKey:e.Key;
    if(k==Key.Escape){Reset();return;}
    if(k is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift)return;
    var m=Keyboard.Modifiers;
    if(!IsPad23(KeyInterop.VirtualKeyFromKey(k))&&(k<Key.F1||k>Key.F24)&&(m&(ModifierKeys.Control|ModifierKeys.Alt))==0){tip.Text="Для букв и цифр удерживай Ctrl или Alt";return;}
    code=KeyInterop.VirtualKeyFromKey(k);mods=(int)m;Reset();
   };
   editor.Children.Add(Caption2("1    Действие",14));editor.Children.Add(actions);
   editor.Children.Add(Caption2("2    Горячая клавиша",14));editor.Children.Add(Pair23(key,Chip("Только клик",()=>{code=mods=0;Reset();})));
   var pad=new WrapPanel();
   foreach(int vk in new[]{103,104,105,100,101,102,97,98,99,96,107,109,106,111,110}){
    var option=Chip(KeyName23(vk),()=>{code=vk;mods=0;Reset();tip.Text="Выбрано "+KeyName23(vk)+"   ·   Сохрани плитку";});
    option.Width=73;option.Padding=new Thickness(3,5,3,5);pad.Children.Add(option);
   }
   var choose=Chip("Выбрать NumPad",()=>{pad.Visibility=pad.IsVisible?Visibility.Collapsed:Visibility.Visible;Dispatcher.BeginInvoke(new Action(()=>tip.BringIntoView()),DispatcherPriority.Loaded);});
   pad.Visibility=Visibility.Collapsed;editor.Children.Add(choose);editor.Children.Add(pad);
   editor.Children.Add(tip);
   var cmds=new WrapPanel();
   var save=Chip("Сохранить плитку",()=>{
    if(actions.SelectedItem is not SearchAction a)return;
    if(code!=0&&Studio.Keys.Any(k=>!ReferenceEquals(k,old)&&k.Code==code&&k.Mods==mods)){tip.Text="Эта клавиша уже на другой плитке";return;}
    if(code!=0&&!IsPad23(code)&&!verify&&(old?.Code!=code||old.Mods!=mods||!Studio.Deck)){
     var h=new WindowInteropHelper(this).Handle;
     if(!Desktop.RegisterHotKey(h,88,(uint)(mods|0x4000),(uint)code)){tip.Text="Клавиша занята. Попробуй другое сочетание.";return;}
     Desktop.UnregisterHotKey(h,88);
    }
    var item=new DeckKey(code,mods,a.Label,a.Keywords);
    if(old==null)Studio.Keys.Add(item);else Studio.Keys[Studio.Keys.FindIndex(k=>ReferenceEquals(k,old))]=item;
    editor.Children.Clear();Draw();Save();
   });
   save.Style=(Style)FindResource("Accent");cmds.Children.Add(save);
   if(old!=null)cmds.Children.Add(Chip("Убрать плитку",()=>{Studio.Keys.Remove(old);editor.Children.Clear();Draw();Save();}));
   cmds.Children.Add(Chip("Отмена",()=>editor.Children.Clear()));
   editor.Children.Add(cmds);Arrive23(editor);Dispatcher.BeginInvoke(new Action(()=>editor.BringIntoView()),DispatcherPriority.Loaded);
  }
  p.Children.Add(Pair23(Caption2("Stream Deck",21),Switch2("Включено",Studio.Deck,v=>{Studio.Deck=v;Draw();})));
  p.Children.Add(msg);p.Children.Add(host);
  p.Children.Add(Chip("＋   Добавить действие",()=>Edit(null)));p.Children.Add(editor);Draw();
  return Board(p);
 }
}
