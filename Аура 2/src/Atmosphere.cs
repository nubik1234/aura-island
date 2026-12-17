using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace Aura;

public enum Sky { Neutral, Sun, Night, Cloud, Fog, Rain, Snow, Storm }

public sealed class Atmosphere : FrameworkElement
{
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly (double X, double Y, double Speed)[] drops = new (double, double, double)[35];
    private readonly Brush sun = Glow(Color.FromArgb(143, 255, 203, 137));
    private readonly Brush moon = Glow(Color.FromArgb(103, 136, 154, 255));
    private readonly Brush fog = Glow(Color.FromArgb(101, 174, 156, 215));
    private readonly Brush storm = Glow(Color.FromArgb(100, 178, 139, 255));
    private readonly Pen rain = new(new SolidColorBrush(Color.FromArgb(105, 199, 183, 255)), 1.2);
    private readonly Brush flake = new SolidColorBrush(Color.FromArgb(155, 227, 224, 255));
    private Sky sky;
    private bool active;
    private double frame = -1;

    public static readonly DependencyProperty CardSkyProperty = DependencyProperty.Register(nameof(CardSky), typeof(Sky), typeof(Atmosphere), new PropertyMetadata(Sky.Neutral, (sender, args) =>
    {
        var effect = (Atmosphere)sender;
        effect.Set((Sky)args.NewValue, true);
    }));

    public Sky CardSky { get => (Sky)GetValue(CardSkyProperty); set => SetValue(CardSkyProperty, value); }
    public bool IsCard { get; set; }

    public Atmosphere()
    {
        IsHitTestVisible = false;
        var random = new Random(841);
        for (var i = 0; i < drops.Length; i++) drops[i] = (random.NextDouble(), random.NextDouble(), .7 + random.NextDouble());
        IsVisibleChanged += (_, _) => Subscribe();
        Loaded += (_, _) => Subscribe();
        Unloaded += (_, _) => CompositionTarget.Rendering -= Animate;
    }

    private bool economy;
    internal void Set(Sky value, bool visible, bool reduced = false)
    {
        economy = reduced;
        if (sky == value && active == visible) return;
        sky = value;
        active = visible;
        Subscribe();
        InvalidateVisual();
    }

    private void Subscribe()
    {
        CompositionTarget.Rendering -= Animate;
        if (active && sky != Sky.Neutral && IsVisible && IsLoaded) CompositionTarget.Rendering += Animate;
    }

    private void Animate(object? sender, EventArgs e)
    {
        var time = clock.Elapsed.TotalSeconds;
        if (time - frame < (economy ? .083 : .041)) return;
        frame = time;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        if (!active || sky == Sky.Neutral) return;
        var w = ActualWidth;
        var h = ActualHeight;
        var t = clock.Elapsed.TotalSeconds;
        if (IsCard) drawing.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), 19, 19));
        if (sky is Sky.Sun or Sky.Night)
        {
            drawing.PushOpacity(.81 + .15 * Math.Sin(t * .84));
            drawing.DrawEllipse(sky == Sky.Sun ? sun : moon, null, new Point(w * .87, h * .22), w * .40, h * .51);
            if (sky == Sky.Sun)
                drawing.DrawEllipse(sun, null, new Point(w * .64 + Math.Sin(t * .55) * 20, h * .31), w * .075, h * .105);
            drawing.Pop();
        }
        if (sky is Sky.Cloud or Sky.Fog)
        {
            drawing.PushOpacity(sky == Sky.Fog ? 1 : .64);
            for (var i = 0; i < 3; i++)
            {
                var drift = Math.Sin(t * .33 + i * 1.75) * w * .12;
                if (IsCard && sky == Sky.Cloud)
                    drawing.DrawEllipse(fog, null, new Point(w * (.65 + i * .09) + drift, h * (.34 + i * .12)), w * .23, h * .29);
                drawing.DrawEllipse(fog, null, new Point(w * (.21 + i * .27) + drift, h * (.31 + i * .19)),
                    w * .43, h * (sky == Sky.Fog ? .17 : .28));
            }
            drawing.Pop();
        }
        if (sky is Sky.Rain or Sky.Storm or Sky.Snow)
        {
            drawing.DrawEllipse(sky == Sky.Storm ? storm : moon, null, new Point(w * .8, h * .35), w * .54, h * .6);
            foreach (var (x, y, speed) in drops)
            {
                var height = ((y + t * speed * (sky == Sky.Snow ? Math.Max(.082, 14 / Math.Max(1,h)) : .64)) % 1) * h;
                var left = x * w;
                if (sky == Sky.Snow)
                    drawing.DrawEllipse(flake, null, new Point(left + Math.Sin(t * .8 + y * 9) * 12, height), speed * 1.15, speed * 1.15);
                else drawing.DrawLine(rain, new Point(left, height), new Point(left - speed * 4, height + speed * 13));
            }
        }
        if (IsCard) drawing.Pop();
    }

    private static Brush Glow(Color center)
    {
        var brush = new RadialGradientBrush();
        brush.GradientStops.Add(new GradientStop(center, 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(center.A / 2), center.R, center.G, center.B), .43));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, center.R, center.G, center.B), 1));
        brush.Freeze();
        return brush;
    }
}


