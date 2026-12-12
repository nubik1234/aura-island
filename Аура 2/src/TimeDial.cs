using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Aura;
internal sealed partial class Island
{
    private readonly List<TimeSpan> laps=new();
    private void ConfigureDial(FrameworkElement view)
    {
        var duration=At<StackPanel>(view,"Duration");
        var lap=At<Button>(view,"Lap");
        var rows=At<StackPanel>(view,"Laps");
        var face=At<TextBlock>(view,"Time");
        At<StackPanel>(view,"AlarmOptions").Visibility=showStopwatch?Visibility.Collapsed:Visibility.Visible;
        lap.Visibility=showStopwatch?Visibility.Visible:Visibility.Collapsed;
        if(showStopwatch)
        {
            void DrawLaps()
            {
                rows.Children.Clear();
                for(int i=laps.Count-1;i>=0;i--)
                {
                    var split=laps[i]-(i>0?laps[i-1]:TimeSpan.Zero);
                    rows.Children.Add(new TextBlock{Text=$"Круг {i+1:00}      +{WatchTime(split)}       {WatchTime(laps[i])}",
                        FontSize=15,FontFamily=new FontFamily("Consolas"),HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,8,0,2)});
                }
            }
            lap.Click+=(_,_)=>{if(stopwatch.IsRunning){laps.Add(stopwatch.Elapsed);DrawLaps();}};
            DrawLaps();
            var clock=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(40)};
            clock.Tick+=(_,_)=>{if(stopwatch.IsRunning)face.Text=WatchTime(stopwatch.Elapsed);lap.IsEnabled=stopwatch.IsRunning;};
            void UpdateClock(){if(face.IsVisible)clock.Start();else clock.Stop();}
            face.IsVisibleChanged+=(_,_)=>UpdateClock();
            face.Unloaded+=(_,_)=>clock.Stop();
            face.FontSize=46;
            return;
        }
        duration.Children.Clear();
        duration.Children.Add(Dial(minutesBox!,1440,"МИНУТЫ"));
        duration.Children.Add(Dial(secondsBox!,59,"СЕКУНДЫ"));
        face.FontSize=41;
        face.Margin=new Thickness(0,5,0,4);
        FrameworkElement Dial(TextBox box,int limit,string title)
        {
            var body=new StackPanel{Width=120,Margin=new Thickness(9,0,9,0),Background=Brushes.Transparent};
            body.Children.Add(new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,FontSize=11,Opacity=.8,HorizontalAlignment=HorizontalAlignment.Center});
            var labels=new Dictionary<int,TextBlock>();
            var digits=new StackPanel{RenderTransform=new TranslateTransform()};
            body.Children.Add(new Border{Child=digits,ClipToBounds=true});
            for(int i=-2;i<=2;i++)
            {
                if(i==0)
                {
                    box.Width=116;box.FontSize=26;box.FontWeight=FontWeights.Bold;box.TextAlignment=TextAlignment.Center;
                    box.Margin=new Thickness(0,2,0,2);box.Padding=new Thickness(2,3,2,3);
                    box.MaxLength=limit==59?2:4;box.ToolTip="Колесо мыши, стрелки или ввод цифр";
                    box.SetResourceReference(ForegroundProperty,"ThemeAccent");
                    digits.Children.Add(box);continue;
                }
                int step=i;
                var label=new TextBlock{FontSize=Math.Abs(i)==1?17:13,Opacity=Math.Abs(i)==1?.66:.32,
                    TextAlignment=TextAlignment.Center,Cursor=Cursors.Hand,Background=Brushes.Transparent};
                labels[i]=label;
                label.MouseLeftButtonDown+=(_,e)=>{Move(step);e.Handled=true;};
                digits.Children.Add(label);
            }
            int Value()=>int.TryParse(box.Text,out var n)?Math.Clamp(n,0,limit):0;
            int Wrap(int n)=>(n+limit+1)%(limit+1);
            void Show()
            {
                foreach(var pair in labels)pair.Value.Text=Wrap(Value()+pair.Key).ToString("00");
                if(!timerSet && int.TryParse(minutesBox?.Text,out int m) && int.TryParse(secondsBox?.Text,out int s)
                    && m is >=0 and <=1440 && s is >=0 and <=59 && m*60+s<=86400)
                    timerLength=TimeSpan.FromSeconds(m*60+s);
            }
            void Move(int step)
            {
                if(timerSet)return;
                box.Text=Wrap(Value()+step).ToString("00");
                digits.RenderTransform.BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(18*Math.Sign(step),0,TimeSpan.FromMilliseconds(150)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});
                Refresh();
            }
            box.Text=Value().ToString("00");
            box.TextChanged+=(_,_)=>Show();
            box.GotKeyboardFocus+=(_,_)=>box.SelectAll();
            box.LostKeyboardFocus+=(_,_)=>box.Text=Value().ToString("00");
            box.PreviewKeyDown+=(_,e)=>{if(e.Key is Key.Up or Key.Down){Move(e.Key==Key.Up?-1:1);e.Handled=true;}};
            body.PreviewMouseWheel+=(_,e)=>{Move(e.Delta>0?-1:1);e.Handled=true;};
            Show();
            return body;
        }
    }
    private static string WatchTime(TimeSpan t)=>$"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}.{t.Milliseconds/10:00}";
}
