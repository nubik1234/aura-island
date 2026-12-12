using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Aura;

internal enum AssistantStage { Listening, Thinking, Done, Error }

public partial class AssistantPopover : Window
{
    public AssistantPopover()
    {
        InitializeComponent();
        Dismiss.Click += (_, _) => Hide();
    }

    internal void Display(string name, AssistantStage stage, string message)
    {
        AssistantName.Text = name;
        Phase.Text = stage switch
        {
            AssistantStage.Listening => "Слушаю", AssistantStage.Thinking => "Думаю…",
            AssistantStage.Error => "Нужна подсказка", _ => "Готово"
        };
        Reply.Text = message;
        MessagePane.Visibility = message.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Eyes.Change(stage);
        Pane.BeginAnimation(OpacityProperty, new DoubleAnimation(.65, 1, TimeSpan.FromMilliseconds(240)));
    }

    internal string Message => Reply.Text;
}

public sealed class AssistantEyes : FrameworkElement
{
    private Brush whites = Brushes.White;
    private Brush pupils = Brushes.Black;
    private Pen smile = new(Brushes.White, 1.5);

    internal void ApplyColors(Brush accent, Brush dark)
    {
        whites = accent;
        pupils = dark;
        smile = new Pen(accent, 1.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        InvalidateVisual();
    }

    private readonly Stopwatch phaseTime = Stopwatch.StartNew();
    private AssistantStage stage;

    public AssistantEyes()
    {
        Loaded += (_, _) => Subscribe();
        IsVisibleChanged += (_, _) => Subscribe();
        Unloaded += (_, _) => CompositionTarget.Rendering -= Frame;
    }

    internal void Change(AssistantStage next)
    {
        stage = next;
        phaseTime.Restart();
        InvalidateVisual();
    }

    private void Subscribe()
    {
        CompositionTarget.Rendering -= Frame;
        if (IsLoaded && IsVisible) CompositionTarget.Rendering += Frame;
    }

    private long rendered;
    private void Frame(object? sender, EventArgs e)
    {
        long now=Environment.TickCount64;
        if(now-rendered<45)return;
        rendered=now; InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var t = phaseTime.Elapsed.TotalSeconds;
        var cx = ActualWidth / 2;
        var cy = ActualHeight * .43;
        for (var index = 0; index < 2; index++)
        {
            var blink = (t + index * .02) % 3.25 > 3.08;
            var wink = stage == AssistantStage.Done && index == 1 && t is > .16 and < .44;
            var eye = new Point(cx + (index == 0 ? -13 : 13), cy);
            if (blink || wink)
            {
                drawing.DrawLine(smile, new Point(eye.X - 6, eye.Y), new Point(eye.X + 6, eye.Y));
                continue;
            }
            var squint = stage == AssistantStage.Thinking && index == 1 ? .72 : 1;
            var pupilX = stage == AssistantStage.Thinking ? 2.8 * Math.Sin(t * 4.8) :
                stage == AssistantStage.Listening ? 2.2 * Math.Sin(t * 1.7) : 0;
            var pupilY = stage == AssistantStage.Thinking ? -2.3 + 1.7 * Math.Cos(t * 4.8) : 0;
            drawing.DrawEllipse(whites, null, eye, 8, 10 * squint);
            drawing.DrawEllipse(pupils, null, new Point(eye.X + pupilX, eye.Y + pupilY), 4.7, 5.7 * squint);
            drawing.DrawEllipse(Brushes.White,null,new Point(eye.X+pupilX-1.6,eye.Y+pupilY-2),1.6,1.6);
            drawing.DrawEllipse(Brushes.LightPink,null,new Point(eye.X+(index==0?-9:9),eye.Y+8),3,1.4);
        }
        if (stage == AssistantStage.Thinking)
        {
            for (var i = 0; i < 3; i++)
            {
                drawing.PushOpacity(.40 + .55 * (.5 + .5 * Math.Sin(t * 8 - i)));
                drawing.DrawEllipse(whites, null, new Point(cx - 6 + i * 6, cy + 16), 1.45, 1.45);
                drawing.Pop();
            }
        }
        else if (stage is AssistantStage.Done or AssistantStage.Listening)
        {
            var mouth = new StreamGeometry();
            using (var path = mouth.Open())
            {
                path.BeginFigure(new Point(cx - 4, cy + 13), false, false);
                path.QuadraticBezierTo(new Point(cx, cy + 20), new Point(cx + 4, cy + 13), true, false);
            }
            drawing.DrawGeometry(null, smile, mouth);
        }
    }
}

