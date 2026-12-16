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
 readonly string[] Hues23=Enumerable.Range(0,6).Select(i=>"accent"+i).ToArray();
 readonly SolidColorBrush[] tints23=Enumerable.Range(0,6).Select(_=>new SolidColorBrush()).ToArray();
 readonly LinearGradientBrush[] panels23=Enumerable.Range(0,6).Select(_=>new LinearGradientBrush(Colors.Transparent,Colors.Transparent,28)).ToArray();
 readonly SolidColorBrush soft23=new(),bright23=new(),deep23=new(),select23=new();
 void SyncPalette23(Color core,Color glow,Color ink){
  soft23.Color=MixColor(ink,Colors.White,.30);
  bright23.Color=MixColor(ink,Colors.White,.82);
  deep23.Color=glow;
  select23.Color=Color.FromArgb(60,ink.R,ink.G,ink.B);
  for(int i=0;i<6;i++){
   double tint=new[]{0,.32,.11,.45,.18,.4}[i];
   tints23[i].Color=i%2==0?MixColor(ink,glow,tint):MixColor(ink,Colors.White,tint);
   var panel=panels23[i];panel.GradientStops[0].Color=MixColor(core,glow,.34+tint*.4);
   panel.GradientStops[1].Color=MixColor(core,Colors.Black,.34);
  }
 }
 SolidColorBrush Paint23(string hex)=>hex switch{
  "ink"=>bright23,"soft"=>soft23,"glow"=>deep23,"selection"=>select23,
  _ when hex.StartsWith("accent",StringComparison.Ordinal)=>tints23[hex[^1]-'0'],
  _=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex))
 };
 Border Glass23(UIElement child,int hue=0,int pad=14){
  var bg=panels23[hue%6];
  return new Border{Child=child,CornerRadius=new CornerRadius(19),Padding=new Thickness(pad),Background=bg,Margin=new Thickness(3)};
 }
 TextBlock Txt23(string s,int size=14,string color="ink",bool bold=false)=>new(){
  Text=s,FontSize=size,Foreground=Paint23(color),FontWeight=bold?FontWeights.Bold:FontWeights.Medium,
  VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.NoWrap};
 TextBlock Glyph23(string glyph,int hue,int size=21){
  var t=Txt23(glyph,size);t.Foreground=Spectrum(hue);t.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");return t;
 }
 static DockPanel Pair23(UIElement left,UIElement right){
  var row=new DockPanel();DockPanel.SetDock(right,Dock.Right);row.Children.Add(right);row.Children.Add(left);return row;}
 static void Arrive23(FrameworkElement el,int delay=0){
  var shift=new TranslateTransform();el.RenderTransform=shift;
  var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
  var wait=TimeSpan.FromMilliseconds(delay);
  el.Opacity=1;
  el.BeginAnimation(OpacityProperty,new DoubleAnimationUsingKeyFrames{KeyFrames={
    new DiscreteDoubleKeyFrame(0,KeyTime.FromTimeSpan(TimeSpan.Zero)),new LinearDoubleKeyFrame(0,KeyTime.FromTimeSpan(wait)),
    new LinearDoubleKeyFrame(1,KeyTime.FromTimeSpan(wait+TimeSpan.FromMilliseconds(280)))},FillBehavior=FillBehavior.Stop});shift.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(15,0,TimeSpan.FromMilliseconds(440)){BeginTime=wait,EasingFunction=ease});
 }
 static void Grow23(FrameworkElement el,int delay,bool vertical=false){
  var scale=new ScaleTransform(vertical?1:0,vertical?0:1);el.RenderTransformOrigin=new Point(0,1);el.RenderTransform=scale;
  scale.BeginAnimation(vertical?ScaleTransform.ScaleYProperty:ScaleTransform.ScaleXProperty,
   new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(680)){BeginTime=TimeSpan.FromMilliseconds(delay),EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
 }
 static void Hover23(Button b){
  var scale=new ScaleTransform();b.RenderTransformOrigin=new Point(.5,.5);b.RenderTransform=scale;
  void Move(double amount){
   var anim=new DoubleAnimation(amount,TimeSpan.FromMilliseconds(160)){EasingFunction=new QuadraticEase()};
   scale.BeginAnimation(ScaleTransform.ScaleXProperty,anim);scale.BeginAnimation(ScaleTransform.ScaleYProperty,anim);}
  b.MouseEnter+=(_,_)=>Move(1.035);b.MouseLeave+=(_,_)=>Move(1);
  b.PreviewMouseDown+=(_,_)=>Move(.95);b.PreviewMouseUp+=(_,_)=>Move(1);
 }
 static Button Bare23(UIElement content,Action click){
  var b=new Button{Content=content,Padding=new Thickness(0),Margin=new Thickness(0),Background=Brushes.Transparent,Cursor=Cursors.Hand};
  b.Template=new ControlTemplate(typeof(Button)){VisualTree=new FrameworkElementFactory(typeof(ContentPresenter))};
  b.Click+=(_,_)=>click();Hover23(b);return b;
 }
}
