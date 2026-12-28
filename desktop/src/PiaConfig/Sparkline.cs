using System.Windows;
using System.Windows.Media;

namespace PiaConfig;

/// <summary>Small line chart for the live download speed samples in the usage card.</summary>
public sealed class Sparkline : FrameworkElement
{
    public Sparkline()
    {
        NoMirror.Apply(this);
    }

    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values),
        typeof(IReadOnlyList<double>),
        typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke),
        typeof(Brush),
        typeof(Sparkline),
        new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<double>? Values
    {
        get => (IReadOnlyList<double>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public Brush Stroke
    {
        get => (Brush)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 1 || height <= 1) return;
        var brush = Stroke;
        if (brush is null || brush == Brushes.Transparent) return;
        var samples = Values;
        var pen = new Pen(brush, 1.8)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        pen.Freeze();
        double bottom = height - 2;
        double top = 2;
        if (samples is null || samples.Count < 2)
        {
            dc.DrawLine(pen, new Point(0, bottom), new Point(width, bottom));
            return;
        }
        double max = 0;
        for (int i = 0; i < samples.Count; i++)
        {
            double value = samples[i];
            if (double.IsFinite(value) && value > max) max = value;
        }
        double scale = max <= 0.0001 ? 0 : (bottom - top) / max;
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            bool first = true;
            for (int i = 0; i < samples.Count; i++)
            {
                double x = samples.Count == 1 ? 0 : i * width / (samples.Count - 1);
                double value = double.IsFinite(samples[i]) && samples[i] > 0 ? samples[i] : 0;
                double y = bottom - value * scale;
                var point = new Point(x, y);
                if (first)
                {
                    ctx.BeginFigure(point, isFilled: false, isClosed: false);
                    first = false;
                }
                else
                {
                    ctx.LineTo(point, isStroked: true, isSmoothJoin: false);
                }
            }
        }
        geometry.Freeze();
        dc.DrawGeometry(null, pen, geometry);
    }
}
