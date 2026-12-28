using System.Windows;
using System.Windows.Media;

namespace PiaConfig;

/// <summary>
/// Draws an embedded high-resolution country flag PNG scaled without distortion inside a
/// rounded box with a 1px theme border, matching the flag style of the design reference.
/// </summary>
public sealed class FlagIcon : FrameworkElement
{
    public static readonly DependencyProperty CountryCodeProperty = DependencyProperty.Register(
        nameof(CountryCode),
        typeof(string),
        typeof(FlagIcon),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BorderBrushProperty = DependencyProperty.Register(
        nameof(BorderBrush),
        typeof(Brush),
        typeof(FlagIcon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public string? CountryCode
    {
        get => (string?)GetValue(CountryCodeProperty);
        set => SetValue(CountryCodeProperty, value);
    }

    public Brush? BorderBrush
    {
        get => (Brush?)GetValue(BorderBrushProperty);
        set => SetValue(BorderBrushProperty, value);
    }

    public FlagIcon()
    {
        NoMirror.Apply(this);
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsInfinity(availableSize.Width) ? 24 : Math.Min(availableSize.Width, 320);
        double height = double.IsInfinity(availableSize.Height) ? 16 : Math.Min(availableSize.Height, 320);
        return new Size(width, height);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 0 || height <= 0) return;

        var image = FlagIconProvider.GetFlag(CountryCode);
        Rect rect;
        if (image is null || image.Width <= 0 || image.Height <= 0)
        {
            rect = new Rect(0, 0, width, height);
        }
        else
        {
            double scale = Math.Min(width / image.Width, height / image.Height);
            double drawWidth = image.Width * scale;
            double drawHeight = image.Height * scale;
            rect = new Rect((width - drawWidth) / 2, (height - drawHeight) / 2, drawWidth, drawHeight);
        }
        double radius = Math.Min(3.5, Math.Min(rect.Width, rect.Height) * 0.24);
        if (image is not null)
        {
            dc.PushClip(new RectangleGeometry(rect, radius, radius));
            dc.DrawImage(image, rect);
            dc.Pop();
        }
        var borderBrush = BorderBrush;
        if (borderBrush is not null && rect.Width > 1 && rect.Height > 1)
        {
            var borderRect = new Rect(rect.X + 0.5, rect.Y + 0.5, Math.Max(0, rect.Width - 1), Math.Max(0, rect.Height - 1));
            dc.DrawRoundedRectangle(null, new Pen(borderBrush, 1), borderRect, radius, radius);
        }
    }
}
