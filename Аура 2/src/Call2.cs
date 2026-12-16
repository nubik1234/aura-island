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
 bool Mic(bool toggle){
  using var devices=new NAudio.CoreAudioApi.MMDeviceEnumerator();
  using var input=devices.GetDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Capture,NAudio.CoreAudioApi.Role.Communications);
  var volume=input.AudioEndpointVolume;if(toggle)volume.Mute=!volume.Mute;return volume.Mute;
 }
 record VoiceCard(string Status,bool Connected,bool? Muted);
 bool? discordMuted;
 bool inCall;
 static VoiceCard ParseVoice23(string[] labels){
  int i=Array.FindIndex(labels,n=>new[]{"Голосовая связь подключена","Голосовая связь установлена","Voice Connected","Голос подключён","Голос подключен","Подключено к голосовому каналу","Подключение установлено","RTC Connected"}.Any(s=>n.Contains(s,StringComparison.OrdinalIgnoreCase)));
  if(i<0){
   int bye=Array.FindIndex(labels,n=>n is "Отключиться" or "Disconnect");
   if(bye<0)return new("Нет голосового подключения",false,null);
   i=Math.Max(0,bye-5);
  }
  var line=labels.Skip(i).Take(9).FirstOrDefault(n=>n.Contains(" /")||n.Contains(" | ")||n.Contains("/ ")||n.Contains(" — "));
  return new(line??"В голосовом канале",true,null);
 }
 static bool? IsMuted23(string label){
  var s=label.ToLowerInvariant().Replace("ё","е").Split('(')[0].Trim();
  if(s is "снять заглушение" or "убрать заглушение" or "перестать заглушать" or "включить микрофон снова" or "отключить заглушение" or "разглушить" or "включить звук" or "отменить заглушение" or "снять заглушку" or "включить микрофон" or "unmute" or "unmute microphone" or "включить звук микрофона")return true;
  if(s is "заглушить" or "выключить микрофон" or "отключить микрофон" or "mute" or "mute microphone")return false;
  return null;
 }
 static VoiceCard PollDiscord23(bool? toggleFrom=null){
  bool found=false;
  foreach(string type in new[]{"Discord","DiscordPTB","DiscordCanary"})
  foreach(var proc in Process.GetProcessesByName(type)){
   using(proc)try{
    var h=proc.MainWindowHandle;if(h==IntPtr.Zero)continue;found=true;
    var result=ReadVoiceWindow23(h,toggleFrom);
    if(result.Connected)return result;
   }catch{}
  }
  return new(found?"Канал не определён":"Открой окно Discord",false,null);
 }
 static VoiceCard ReadVoiceWindow23(IntPtr h,bool? toggleFrom=null){
    var root=UI.AutomationElement.FromHandle(h);
    var cache=new UI.CacheRequest();
    cache.Add(UI.AutomationElement.NameProperty);cache.Add(UI.AutomationElement.ControlTypeProperty);
    using var scope=cache.Activate();
    UI.Condition Is(UI.ControlType c)=>new UI.PropertyCondition(UI.AutomationElement.ControlTypeProperty,c);
    var nodes=root.FindAll(UI.TreeScope.Descendants,new UI.OrCondition(Is(UI.ControlType.Button),Is(UI.ControlType.CheckBox),Is(UI.ControlType.Hyperlink),Is(UI.ControlType.Text),Is(UI.ControlType.StatusBar)))
      .Cast<UI.AutomationElement>().ToArray();
    var labels=nodes.Select(x=>x.Cached.Name??"").ToArray();
    var card=ParseVoice23(labels);
    if(!card.Connected)return card;
    int index=Array.FindIndex(labels,n=>n is "Больше настроек микрофона" or "More Microphone Settings" or "Настройки микрофона" or "Microphone Options");
    var possible=Enumerable.Range(0,nodes.Length)
      .Where(i=>(nodes[i].Cached.ControlType==UI.ControlType.Button||nodes[i].Cached.ControlType==UI.ControlType.CheckBox)&&IsMuted23(labels[i])!=null).ToArray();
    var nearby=possible.Where(i=>i<index&&index-i<=3).ToArray();
    if(nearby.Length==1)possible=nearby;
    if(possible.Length!=1)return card;
    var button=nodes[possible[0]];var current=IsMuted23(labels[possible[0]]);
    if(button.TryGetCurrentPattern(UI.TogglePattern.Pattern,out var pattern)){
      var toggle=(UI.TogglePattern)pattern;
      var state=toggle.Current.ToggleState;
      if(state==UI.ToggleState.Indeterminate)return card;
      current=state==UI.ToggleState.On;
      if(toggleFrom.HasValue&&toggleFrom==current&&button.Current.IsEnabled&&toggle.Current.ToggleState==state)toggle.Toggle();
    }else if(button.TryGetCurrentPattern(UI.InvokePattern.Pattern,out var invoke)){
      if(toggleFrom.HasValue&&toggleFrom==current&&IsMuted23(button.Current.Name)==current&&button.Current.IsEnabled)
        ((UI.InvokePattern)invoke).Invoke();
    }else return card;
    return card with{Muted=current};
 }
 readonly System.Threading.SemaphoreSlim callGate=new(1,1);
 bool switchingMic;
 void ApplyVoice23(VoiceCard card){
  inCall=card.Connected;discordMuted=card.Muted;callState=card.Status;
  try{muted=Mic(false);}catch{muted=false;}
  UpdateBadge();
 }
 async void CheckCall(){
  if(!Studio.Discord||!callGate.Wait(0))return;
  try{
   var card=await Task.Run(()=>PollDiscord23());
   if(Studio.Discord&&!closing)ApplyVoice23(card);
  }catch{callState="Нет доступа к Discord";}
  finally{callGate.Release();}
 }
 async void VoiceButton23(){
  if(!Studio.Discord){Toast2("Включи показ голосового канала в параметрах связи");return;}
  if(switchingMic)return;
  switchingMic=true;
  var expected=discordMuted;
  await callGate.WaitAsync();
  try{
   if(!Studio.Discord||closing)return;
   if(expected==null){Toast2("Микрофон Discord недоступен. Проверь подключение в параметрах.");return;}
   await Task.Run(()=>PollDiscord23(expected));
   for(int i=0;i<4;i++){
    await Task.Delay(i==0?180:350);
    var result=await Task.Run(()=>PollDiscord23());
    if(result.Muted==!expected){
     ApplyVoice23(result);
     Toast2(expected.Value?"Микрофон Discord включён":"Микрофон Discord выключен");return;
    }
    if(i==3)ApplyVoice23(result);
   }
   Toast2("Discord не подтвердил переключение. Проверь значок микрофона.");
  }catch{Toast2("Не удалось переключить микрофон Discord");}
  finally{callGate.Release();switchingMic=false;}
 }
 void FlipMic(){
  try{muted=Mic(true);Toast2(muted?"Микрофон Windows выключен":"Микрофон Windows включён");UpdateBadge();}
  catch{Toast2("Микрофон недоступен");}
 }
 void UpdateBadge(){
  At<Border>(pill,"Muted2").Visibility=Studio.Discord&&(muted||discordMuted==true)?Visibility.Visible:Visibility.Collapsed;
  if(screen!="Обзор"||page.Content is not FrameworkElement view)return;
  if(view.FindName("Call2") is Button b&&Studio.Discord){
   bool off=discordMuted??muted;
   var target=discordMuted.HasValue?"Discord":"Недоступен";
   var signature=callState+off+target+inCall;
   if(!Equals(b.Tag,signature)){
    b.Tag=signature;
    var label=Txt23(callState,14,"#FFFFFF",true);label.Margin=new Thickness(10,0,8,0);
    var status=new DockPanel();status.Children.Add(Glyph23("\uE7F6",inCall?1:0));
    status.Children.Add(label);
    var control=Txt23(!discordMuted.HasValue?"Нет доступа к микрофону":(off?"Включить":"Выключить")+" микрофон · "+target,13,off?"#FF9CAD":"accent1",true);
    b.Content=Glass23(Pair23(status,control),inCall?1:0,11);
    b.ToolTip=target=="Discord"?"Только в Discord":"Открой окно Discord";
   }
  }
  if(view.FindName("Game2") is TextBlock t){
   t.Text=game==null?"":GameLine23();
   var live=At<Border>(view,"LiveGame");if(game!=null&&live.Visibility!=Visibility.Visible)Arrive23(live);
   live.Visibility=game==null?Visibility.Collapsed:Visibility.Visible;}
 }
 Border Coming23(string name){
  var chip=Txt23("СКОРО",11,"accent0",true);
  return Glass23(Pair23(Txt23(name,15,"ink",true),chip),0,13);
 }
 Border SessionSettings(){
  var p=new StackPanel();p.Children.Add(Caption2("Связь и игры",21));
  var test=Caption2(Studio.Discord?callState:"Показ канала выключен",14);
  p.Children.Add(Switch2("Показывать голосовой канал Discord",Studio.Discord,v=>{
   Studio.Discord=v;if(!v){inCall=false;discordMuted=null;callState="Discord";}
   test.Text=v?"Ищу голосовой канал…":"Показ канала выключен";CheckCall();UpdateBadge();
  }));
  var refresh=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
  refresh.Tick+=(_,_)=>{if(Studio.Discord)test.Text=callState+(discordMuted.HasValue?"   ·   Микрофон Discord "+(discordMuted.Value?"выключен":"включён"):"   ·   Кнопка Discord недоступна");};
  test.IsVisibleChanged+=(_,_)=>refresh.IsEnabled=test.IsVisible;
  test.Unloaded+=(_,_)=>refresh.Stop();
  p.Children.Add(Caption2("Открой Discord. Если доступна кнопка микрофона канала, управление работает внутри Discord. Отдельная кнопка Windows действует на все программы.",13));
  p.Children.Add(test);
  var actions=new WrapPanel();
  actions.Children.Add(Chip("Проверить подключение",async ()=>{
   if(!Studio.Discord){test.Text="Сначала включи показ канала";return;}
   test.Text="Проверяю Discord…";
   await callGate.WaitAsync();
   try{
    ApplyVoice23(await Task.Run(()=>PollDiscord23()));
    test.Text=callState+(discordMuted.HasValue?"   ·   Микрофон Discord "+(discordMuted.Value?"выключен":"включён"):"   ·   Кнопка Discord недоступна");
   }catch{test.Text="Не удалось проверить Discord";}finally{callGate.Release();}
  }));
  actions.Children.Add(Chip("Микрофон Windows",FlipMic));
  p.Children.Add(actions);
  actions.Children.Add(Chip("Микрофон Discord",VoiceButton23));
  if(Studio.Sessions.Count==0)return Board(p);
  p.Children.Add(Caption2("История сессий",18));
  int slot=0;
  foreach(var summary in Studio.Sessions){
   var lines=summary.Split('\n');var card=new StackPanel();
   card.Children.Add(Txt23("🎮   "+lines[0],16,"#FFFFFF",true));
   foreach(var line in lines.Skip(1)){var row=Txt23(line,14,Hues23[1]);row.Margin=new Thickness(0,5,0,0);row.TextWrapping=TextWrapping.Wrap;card.Children.Add(row);}
   var tile=Glass23(card,slot%4);p.Children.Add(tile);tile.Loaded+=(_,_)=>Arrive23(tile);slot++;
  }
  return Board(p);
 }
}
