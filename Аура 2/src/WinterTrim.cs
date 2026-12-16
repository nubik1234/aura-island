using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Aura;

internal sealed class WinterTrim : FrameworkElement
{
    private readonly Brush halo = new RadialGradientBrush(Color.FromArgb(105,255,190,75),Colors.Transparent);
    private readonly Pen wire = new(new SolidColorBrush(Color.FromArgb(190,126,104,75)),.9);
    private readonly Brush frost = new LinearGradientBrush(Colors.White, Color.FromRgb(181,205,245),90);
    private readonly Brush velvet = new LinearGradientBrush(Color.FromRgb(255,87,83),Color.FromRgb(156,12,43),80);
    protected override void OnRender(DrawingContext dc)
    {
        double w=ActualWidth-19, h=ActualHeight-21;
        if(w<80 || h<28) return;
        var random=new Random(124);
        var snow=new StreamGeometry();
        using(var path=snow.Open())
        {
            path.BeginFigure(new Point(24,7),true,true);
            for(double x=26;x<w-10;x+=5)
                path.LineTo(new Point(x,3+random.NextDouble()*2.2),true,true);
            path.LineTo(new Point(w-5,8),true,true);
            for(double x=w-9;x>29;x-=6)
            {
                double tip=random.Next(5)==0?6:1;
                path.QuadraticBezierTo(new Point(x-2,11+tip),new Point(x-6,9),true,true);
            }
        }
        dc.DrawGeometry(frost,null,snow);
        int n=(int)((w-52)/21);
        double dx=(w-52)/n;
        for(int i=0;i<n;i++)
        {
            double x=36+i*dx;
            var loop=new StreamGeometry();
            using(var g=loop.Open())
            {
                g.BeginFigure(new Point(x,h-1),false,false);
                g.QuadraticBezierTo(new Point(x+dx*.5,h+15),new Point(x+dx,h-1),true,false);
            }
            dc.DrawGeometry(null,wire,loop);
            Bulb(x+dx*.5,h+7);
            if(i%2==0)Bulb(x+4,8);
        }
        foreach(double x in new[]{26d,w-6})
        {
            dc.DrawLine(wire,new Point(x,h-7),new Point(x,h+13));
            Bulb(x,h+2); Bulb(x,h+13);
        }
        void Bulb(double x,double y)
        {
            var p=new Point(x,y);
            dc.DrawEllipse(halo,null,p,7.5,7.5);
            dc.DrawEllipse(Brushes.LemonChiffon,null,p,1.8,1.8);
        }
        dc.DrawGeometry(velvet,null,Geometry.Parse("M 5,11 Q 18,9 31,11 L 22,35 Q 8,30 5,11 Z"));
        dc.PushTransform(new RotateTransform(17,26,21));
        dc.DrawRoundedRectangle(frost,null,new Rect(22,6,9,30),4.5,4.5);
        dc.Pop();
        dc.DrawEllipse(frost,null,new Point(6,11),5,5);
    }
}

internal sealed partial class Island
{
    private readonly System.Windows.Controls.Grid frame2 = new();
    private readonly WinterTrim winter = new(){IsHitTestVisible=false};
    private readonly ScaleTransform beat = new();
    private readonly System.Windows.Controls.Border flash = new(){ IsHitTestVisible=false, Opacity=0 };
    private bool winterMode;
    private double FoldedHeight => winterMode ? Short+29 : Short;
    private void InitStage()
    {
        Content=frame2;
        lyricClock.Tick+=(_,_)=>PaintSong();
        frame2.Children.Add(shell);
        frame2.Children.Add(winter);
        layers.Children.Insert(1,flash);
        flash.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty,"ThemeHero");
        frame2.RenderTransformOrigin=new Point(.5,.5);
        frame2.RenderTransform=beat;
        compactWave.LevelChanged += PulseIsland;
        UpdateTrim();
        Height=FoldedHeight;
    }
    private void UpdateTrim()
    {
        winterMode=settings.WinterMode ?? (settings.FestiveDecorations || DateTime.Now.Month is 12 or 1);
        winter.Visibility=winterMode?Visibility.Visible:Visibility.Collapsed;
        var pad=winterMode?new Thickness(19,8,19,21):new Thickness(0);
        if(shell.Margin!=pad){shell.Margin=pad;if(IsLoaded)Position();}
        if(!opened&&!transitioning && Height!=FoldedHeight+Math.Abs(stretchY)) Height=FoldedHeight+Math.Abs(stretchY);
    }
    private void PulseIsland(double value)
    {
        var energy = settings.PulseIsland && !opened && !transitioning && settings.PerformanceProfile!=2
            && compactWave.Active ? Math.Clamp(value*1.35,0,1) : 0;
        var on = settings.PulseIsland && !opened && !transitioning && compactWave.Active && settings.PerformanceProfile!=2;
        beat.ScaleX=on?.977+.023*energy:1;
        beat.ScaleY=on?.91+.09*energy:1;
        flash.Opacity=energy*.48;
    }
}
