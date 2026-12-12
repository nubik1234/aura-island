using System;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using NAudio.CoreAudioApi;

namespace Aura;

public sealed class MusicWave : FrameworkElement
{
    private static readonly Stopwatch clock = Stopwatch.StartNew();
    public static readonly DependencyProperty BarBrushProperty = DependencyProperty.Register(nameof(BarBrush),
        typeof(Brush), typeof(MusicWave), new FrameworkPropertyMetadata(Brushes.MediumPurple,
            FrameworkPropertyMetadataOptions.AffectsRender));
    public Brush BarBrush { get => (Brush)GetValue(BarBrushProperty); set => SetValue(BarBrushProperty, value); }

    private static MMDeviceEnumerator? devices;
    private static MMDevice? speakers;
    private static long lastSample;
    private static double level;
    internal event Action<double>? LevelChanged;
    private bool active;
    private long lastFrame;
    private readonly double[] bars = new double[9];

    public MusicWave()
    {
        IsHitTestVisible = false;
        Loaded += (_, _) => UpdateSubscription();
        Unloaded += (_, _) => CompositionTarget.Rendering -= Frame;
        IsVisibleChanged += (_, _) => UpdateSubscription();
    }

    public bool Active
    {
        get => active;
        set
        {
            if (active == value) return;
            active = value;
            UpdateSubscription();
            InvalidateVisual();
        }
    }

    private void UpdateSubscription()
    {
        CompositionTarget.Rendering -= Frame;
        if (active && IsLoaded && IsVisible) CompositionTarget.Rendering += Frame;
    }

    private void Frame(object? sender, EventArgs args)
    {
        var elapsed = clock.ElapsedMilliseconds;
        if (elapsed - lastFrame < 30) return;
        lastFrame = elapsed;
        if (elapsed - lastSample >= 30)
        {
            lastSample = elapsed;
            try
            {
                devices ??= new MMDeviceEnumerator();
                speakers ??= devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                var peak = speakers.AudioMeterInformation.MasterPeakValue;
                var sensitivity = Math.Pow(Math.Max(0, peak - .0015), .46);
                level += (sensitivity - level) * (sensitivity > level ? .72 : .24);
            }
            catch (Exception)
            {
                speakers?.Dispose();
                speakers = null; level=0;
                level *= 0.8;
            }
        }
        LevelChanged?.Invoke(level);
        var time = elapsed / 1000d;
        for (var index = 0; index < bars.Length; index++)
        {
            var rhythm = .54 + .28 * Math.Sin(time * (6 + index * .39) + index * 1.7)
                + .18 * Math.Sin(time * 10 + index * 2.1);
            var target = Math.Clamp(.09 + level * rhythm * 2.8, .10, .96);
            bars[index] += (target - bars[index]) * (target > bars[index] ? .74 : .31);
        }
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var step = ActualWidth / bars.Length;
        if (step < 1 || ActualHeight < 2) return;
        var width = step * .58;
        var bottom = ActualHeight - 2;
        drawing.PushOpacity(active ? 1 : .42);
        for (var index = 0; index < bars.Length; index++)
        {
            var height = active ? Math.Max(2, bars[index] * (ActualHeight - 4)) : 2;
            var x = step * index + (step - width) / 2;
            drawing.DrawRoundedRectangle(BarBrush, null, new Rect(x, bottom - height, width, height), width / 2, width / 2);
        }
        drawing.Pop();
    }
}

public sealed class RevealBar : FrameworkElement
{
    public static readonly DependencyProperty FractionProperty = DependencyProperty.Register(nameof(Fraction),
        typeof(double), typeof(RevealBar), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register("Progress",
        typeof(double), typeof(RevealBar), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Fraction { get => (double)GetValue(FractionProperty); set => SetValue(FractionProperty, value); }
    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(nameof(TrackBrush),
        typeof(Brush), typeof(RevealBar), new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty FillBrushProperty = DependencyProperty.Register(nameof(FillBrush),
        typeof(Brush), typeof(RevealBar), new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    public Brush TrackBrush { get => (Brush)GetValue(TrackBrushProperty); set => SetValue(TrackBrushProperty, value); }
    public Brush FillBrush { get => (Brush)GetValue(FillBrushProperty); set => SetValue(FillBrushProperty, value); }

    public RevealBar()
    {
        Loaded += (_, _) =>
        {
            BeginAnimation(ProgressProperty, new DoubleAnimation(0, Fraction, TimeSpan.FromMilliseconds(650))
            {
                EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut }
            });
        };
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var width = ActualWidth * Math.Clamp((double)GetValue(ProgressProperty), 0, 1);
        drawing.DrawRoundedRectangle(TrackBrush, null, new Rect(0, 0, ActualWidth, ActualHeight), 3, 3);
        drawing.DrawRoundedRectangle(FillBrush, null, new Rect(0, 0, width, ActualHeight), 3, 3);
    }
}

public sealed class ReportCard : Border
{
    public ReportCard()
    {
        Loaded += (_, _) =>
        {
            if (DataContext is not ReportEntry) return;
            var transform = new TranslateTransform(0, 12);
            RenderTransform = transform;
            Opacity = 0;
            BeginAnimation(OpacityProperty, new DoubleAnimation(.35, 1, TimeSpan.FromMilliseconds(230)));
            transform.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(280))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        };
    }
}

internal sealed record ReportEntry(string Name, string Time, ImageSource? Icon, double Fraction);


