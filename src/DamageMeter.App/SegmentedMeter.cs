using System.Windows;
using System.Windows.Media;

namespace DamageMeter.App;

/// <summary>Draws a compact instrument; it does not interpret combat events.</summary>
public sealed class SegmentedMeter : FrameworkElement
{
    private const int SegmentCount = 20;
    private static readonly Brush Frame = MakeBrush(Color.FromRgb(105, 123, 128));
    private static readonly Brush Inside = MakeBrush(Color.FromRgb(14, 25, 29));
    private static readonly Brush Unlit = MakeBrush(Color.FromRgb(36, 52, 57));
    private static readonly Brush[] SegmentColors = Enumerable.Range(0, SegmentCount)
        .Select(index => MeterPalette.Gradient((double)index / (SegmentCount - 1))).ToArray();
    private static readonly Pen OuterPen = MakePen(Frame, 1);

    public static readonly DependencyProperty HasValueProperty = DependencyProperty.Register(
        nameof(HasValue), typeof(bool), typeof(SegmentedMeter),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender, OnHasValueChanged));
    public static readonly DependencyProperty IsCalibratingProperty = DependencyProperty.Register(
        nameof(IsCalibrating), typeof(bool), typeof(SegmentedMeter),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(SegmentedMeter),
        new FrameworkPropertyMetadata(0d, OnLevelChanged));
    public static readonly DependencyProperty RevisionProperty = DependencyProperty.Register(
        nameof(Revision), typeof(long), typeof(SegmentedMeter),
        new FrameworkPropertyMetadata(0L, OnRevisionChanged));

    private static readonly DependencyProperty DisplayLevelProperty = DependencyProperty.Register(
        nameof(DisplayLevel), typeof(double), typeof(SegmentedMeter),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty TrailLevelProperty = DependencyProperty.Register(
        nameof(TrailLevel), typeof(double), typeof(SegmentedMeter),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty FlashProperty = DependencyProperty.Register(
        nameof(Flash), typeof(double), typeof(SegmentedMeter),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    public bool HasValue { get => (bool)GetValue(HasValueProperty); set => SetValue(HasValueProperty, value); }
    public bool IsCalibrating { get => (bool)GetValue(IsCalibratingProperty); set => SetValue(IsCalibratingProperty, value); }
    public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public long Revision { get => (long)GetValue(RevisionProperty); set => SetValue(RevisionProperty, value); }
    private double DisplayLevel => (double)GetValue(DisplayLevelProperty);
    private double TrailLevel => (double)GetValue(TrailLevelProperty);
    private double Flash => (double)GetValue(FlashProperty);

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth < 8 || ActualHeight < 16) return;
        dc.DrawRectangle(Inside, OuterPen, new Rect(0.5, 0.5, ActualWidth - 1, ActualHeight - 1));
        const double padding = 3;
        const double gap = 1.5;
        var available = ActualHeight - padding * 2 - gap * (SegmentCount - 1);
        if (available <= 0) return;
        var segmentHeight = available / SegmentCount;
        for (var index = 0; index < SegmentCount; index++)
        {
            var y = ActualHeight - padding - segmentHeight - index * (segmentHeight + gap);
            var rect = new Rect(padding, y, ActualWidth - padding * 2, segmentHeight);
            dc.DrawRectangle(Unlit, null, rect);
            if (!HasValue) continue;
            if (!IsCalibrating)
            {
                // The lit portion responds quickly; the dimmer layer follows it more slowly.
                var lit = Math.Clamp(DisplayLevel * SegmentCount - index, 0, 1);
                var trail = Math.Clamp(TrailLevel * SegmentCount - index, 0, 1) * 0.3;
                var opacity = Math.Max(lit, trail);
                if (opacity <= 0) continue;
                dc.PushOpacity(opacity);
                dc.DrawRectangle(SegmentColors[index], null, rect);
                dc.Pop();
                if (lit > 0)
                {
                    dc.PushOpacity(lit * Math.Clamp(Flash, 0, 1) * 0.18);
                    dc.DrawRectangle(Brushes.White, null, rect);
                    dc.Pop();
                }
            }
        }
    }

    private static void OnLevelChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        var meter = (SegmentedMeter)target;
        var next = (double)args.NewValue;
        meter.BeginAnimation(DisplayLevelProperty, MeterAnimation.Level(next));
        meter.BeginAnimation(TrailLevelProperty, MeterAnimation.Trail(next));
    }

    private static void OnHasValueChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if ((bool)args.NewValue) return;
        var meter = (SegmentedMeter)target;
        meter.BeginAnimation(DisplayLevelProperty, null);
        meter.BeginAnimation(TrailLevelProperty, null);
        meter.SetValue(DisplayLevelProperty, 0d);
        meter.SetValue(TrailLevelProperty, 0d);
    }

    private static void OnRevisionChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        var meter = (SegmentedMeter)target;
        meter.BeginAnimation(FlashProperty, MeterAnimation.Pulse());
    }

    private static Brush MakeBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Pen MakePen(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness);
        pen.Freeze();
        return pen;
    }
}
