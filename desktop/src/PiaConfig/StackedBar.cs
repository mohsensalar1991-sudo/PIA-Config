using System.Windows;
using System.Windows.Media;

namespace PiaConfig;

/// <summary>Segmented progress bar: healthy servers in green and failed servers in red against the total.</summary>
public sealed class StackedBar : FrameworkElement
{
    public StackedBar()
    {
        NoMirror.Apply(this);
    }

    public static readonly DependencyProperty HealthyCountProperty = DependencyProperty.Register(
        nameof(HealthyCount), typeof(int), typeof(StackedBar),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FailedCountProperty = DependencyProperty.Register(
        nameof(FailedCount), typeof(int), typeof(StackedBar),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TotalCountProperty = DependencyProperty.Register(
        nameof(TotalCount), typeof(int), typeof(StackedBar),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(StackedBar),
        new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty HealthyBrushProperty = DependencyProperty.Register(
        nameof(HealthyBrush), typeof(Brush), typeof(StackedBar),
        new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FailedBrushProperty = DependencyProperty.Register(
        nameof(FailedBrush), typeof(Brush), typeof(StackedBar),
        new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    public int HealthyCount
    {
        get => (int)GetValue(HealthyCountProperty);
        set => SetValue(HealthyCountProperty, value);
    }

    public int FailedCount
    {
        get => (int)GetValue(FailedCountProperty);
        set => SetValue(FailedCountProperty, value);
    }

    public int TotalCount
    {
        get => (int)GetValue(TotalCountProperty);
        set => SetValue(TotalCountProperty, value);
    }

    public Brush TrackBrush
    {
        get => (Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public Brush HealthyBrush
    {
        get => (Brush)GetValue(HealthyBrushProperty);
        set => SetValue(HealthyBrushProperty, value);
    }

    public Brush FailedBrush
    {
        get => (Brush)GetValue(FailedBrushProperty);
        set => SetValue(FailedBrushProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 0 || height <= 0) return;
        double radius = Math.Min(height / 2, 3);
        var track = TrackBrush;
        if (track is not null && track != Brushes.Transparent)
        {
            dc.DrawRoundedRectangle(track, null, new System.Windows.Rect(0, 0, width, height), radius, radius);
        }
        int total = Math.Max(0, TotalCount);
        if (total <= 0) return;
        int healthy = Math.Clamp(HealthyCount, 0, total);
        int failed = Math.Clamp(FailedCount, 0, total - healthy);
        double x = 0;
        if (healthy > 0)
        {
            double segment = width * healthy / total;
            var brush = HealthyBrush;
            if (brush is not null && brush != Brushes.Transparent)
            {
                dc.DrawRoundedRectangle(brush, null, new System.Windows.Rect(x, 0, segment, height), radius, radius);
            }
            x += segment;
        }
        if (failed > 0 && x < width)
        {
            double gap = healthy > 0 && width - x > 2 ? 2 : 0;
            double segment = Math.Max(0, Math.Min(width - x - gap, width * failed / total - gap));
            var brush = FailedBrush;
            if (brush is not null && brush != Brushes.Transparent && segment > 0)
            {
                dc.DrawRoundedRectangle(brush, null, new System.Windows.Rect(x + gap, 0, segment, height), radius, radius);
            }
        }
    }
}
