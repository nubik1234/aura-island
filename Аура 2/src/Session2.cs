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
 string machine="ЦП · ОЗУ · GPU",gameName="",callState="Discord";
 bool muted,monitoring;
 Process? game,monitor2;
 DateTime started;
 readonly List<double> samples2=new();
 string FpsPath=>Path.Combine(Preferences.Folder,"PresentMon-2.6.1-x64.exe");
 static bool Trusted(byte[] bytes)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))=="809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A";
 async Task GetFps(Button button){
  button.IsEnabled=false;button.Content="Загрузка…";
  try{
   using var client=new System.Net.Http.HttpClient();
   var bytes=await client.GetByteArrayAsync("https://github.com/GameTechDev/PresentMon/releases/download/v2.6.1/PresentMon-2.6.1-x64.exe");
   if(!Trusted(bytes))throw new IOException();
   Directory.CreateDirectory(Preferences.Folder);await File.WriteAllBytesAsync(FpsPath,bytes);
   button.Content="PresentMon готов со следующей игры";
  }catch{button.Content="Повторить загрузку";button.IsEnabled=true;}
 }
 void TrackFps(int pid){
  try{
   if(!File.Exists(FpsPath)||!Trusted(File.ReadAllBytes(FpsPath)))return;
   var proc=new Process{StartInfo=new ProcessStartInfo(FpsPath,$"--process_id {pid} --output_stdout --v1_metrics --no_console_stats --session_name Aura{Environment.ProcessId} --terminate_on_proc_exit"){CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true}};
   int index=-1,count=0;double sum=0;
   proc.OutputDataReceived+=(_,e)=>{
    if(e.Data==null)return;var cols=e.Data.Split(',');
    if(index<0){index=Array.IndexOf(cols,"MsBetweenPresents");return;}
    if(cols.Length<=index||!double.TryParse(cols[index],System.Globalization.CultureInfo.InvariantCulture,out double ms)||ms<=0||ms>2000)return;
    sum+=ms;count++;if(sum<1000)return;
    lock(samples2)if(monitor2==proc)samples2.Add(count*1000/sum);
    sum=count=0;
   };
   if(proc.Start()){monitor2=proc;proc.BeginOutputReadLine();proc.BeginErrorReadLine();}
  }catch{}
 }
 string GameLine23(){
  lock(samples2)return "🎮  "+gameName+"  ·  "+Format(DateTime.Now-started)+(samples2.Count==0?"":$"  ·  {samples2[^1]:0} FPS");
 }
 string Stats2(){lock(samples2)return samples2.Count==0?"FPS недоступен":$"FPS  {samples2.Average():0} средний · {samples2.Min():0} мин. за секунду";}
 readonly double[] totalLoad=new double[3];
 readonly int[] loadCount=new int[3];
 void RecordLoad(params string[] values){
  for(int i=0;i<values.Length;i++)
   if(double.TryParse(values[i].Replace("%","").Trim(),out var n)){totalLoad[i]+=n;loadCount[i]++;}
 }
 string AverageLoad(){
  string Value(int i)=>loadCount[i]==0?"—":(totalLoad[i]/loadCount[i]).ToString("0")+"%";
  return $"В среднем   ЦП {Value(0)}   ОЗУ {Value(1)}   GPU {Value(2)}";
 }
 void EndSession(){
  if(game==null)return;
  Process? proc;lock(samples2){proc=monitor2;monitor2=null;}
  try{if(proc!=null&&!proc.HasExited)proc.Kill();}catch{}proc?.Dispose();
  var summary=$"{gameName} · {started:dd.MM HH:mm} · {Format(DateTime.Now-started)}\n{Stats2()}\n{AverageLoad()}";
  Studio.Sessions.Insert(0,summary);game.Dispose();game=null;Save();Toast2(summary,7500);
 }
 void SessionTick(){
  if(!Studio.Games)return;
  if(game!=null){if(game.HasExited)EndSession();return;}
  var (name,_,pid)=Desktop.Foreground();if(pid==0||name.Length==0)return;
  try{
   using var candidate=Process.GetProcessById(pid);
   string path="";try{path=candidate.MainModule?.FileName??"";}catch(System.ComponentModel.Win32Exception){}
   if(!path.Contains(@"\steamapps\common\",StringComparison.OrdinalIgnoreCase) &&
      !("cs2,dota2,VALORANT-Win64-Shipping,FortniteClient-Win64-Shipping,GTA5,BeamNG.drive.x64,Minecraft.Windows,RobloxPlayerBeta,"+Studio.ExtraGames)
       .Split(',',StringSplitOptions.TrimEntries).Any(n=>string.Equals(n,name+".exe",StringComparison.OrdinalIgnoreCase)||string.Equals(n,name,StringComparison.OrdinalIgnoreCase)))return;
   game=Process.GetProcessById(pid);gameName=FriendlyName(name);started=DateTime.Now;Array.Clear(totalLoad);Array.Clear(loadCount);
   lock(samples2)samples2.Clear();
   TrackFps(pid);Toast2("Игровая сессия начата · "+name);
  }catch{}
 }
 readonly Dictionary<string,CounterSample> previousGpu=new();
 string ReadGpu(){
  try{
   var table=new PerformanceCounterCategory("GPU Engine").ReadCategory()["Utilization Percentage"];if(table==null)return "—";
   double total=0;bool valid=false;
   foreach(InstanceData data in table.Values){
    if(!data.InstanceName.Contains("engtype_3D"))continue;
    if(previousGpu.TryGetValue(data.InstanceName,out var sample)){total+=CounterSample.Calculate(sample,data.Sample);valid=true;}
    previousGpu[data.InstanceName]=data.Sample;
   }
   if(valid)return Math.Clamp(total,0,100).ToString("0")+"%";
  }catch{}
  return "—";
 }
 async void MachineTick(){
  if(monitoring||(!floats.ContainsKey("Система")&&game==null))return;
  monitoring=true;
  try{var active=game;var snap=WindowsMonitor.Read();var gpu=await Task.Run(ReadGpu);
   if(active!=null&&active==game)RecordLoad(snap.CpuText,snap.RamText,gpu);
   machine=$"ЦП   {snap.CpuText}    ОЗУ   {snap.RamText}    GPU 3D   {gpu}";
  }catch{}finally{monitoring=false;}
 }
 void ExtraTick(){
  if((int)uptime.Elapsed.TotalSeconds%3==0){CheckCall();MachineTick();}
  WidgetTick();UpdateBadge();
 }
}
