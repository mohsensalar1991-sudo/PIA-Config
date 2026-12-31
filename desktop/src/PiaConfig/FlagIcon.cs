using System.Windows;
using System.Windows.Media;

namespace PiaConfig;

/// <summary>
/// Draws an embedded high-resolution country flag PNG scaled without distortion, centered inside
/// its layout rect. The PNG images already carry transparent rounded corners.
/// </summary>
public sealed class FlagIcon : FrameworkElement
{
    public static readonly DependencyProperty CountryCodeProperty = DependencyProperty.Register(
        nameof(CountryCode),
        typeof(string),
        typeof(FlagIcon),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public string? CountryCode
    {
        get => (string?)GetValue(CountryCodeProperty);
        set => SetValue(CountryCodeProperty, value);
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

        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        double scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1;
        double scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1;
        double pixelWidth = Math.Max(1, Math.Round(width * scaleX));
        double pixelHeight = Math.Max(1, Math.Round(height * scaleY));
        var image = FlagIconProvider.GetFlag(CountryCode, (int)pixelWidth);
        Rect rect;
        if (image is null || image.Width <= 0 || image.Height <= 0)
        {
            rect = new Rect(0, 0, pixelWidth / scaleX, pixelHeight / scaleY);
        }
        else
        {
            double aspect = image.Width / image.Height;
            double drawPixelWidth = pixelWidth;
            double drawPixelHeight = pixelHeight;
            if (pixelWidth / pixelHeight > aspect)
            {
                drawPixelWidth = Math.Max(1, Math.Round(pixelHeight * aspect));
            }
            else
            {
                drawPixelHeight = Math.Max(1, Math.Round(pixelWidth / aspect));
            }
            double x = Math.Round((pixelWidth - drawPixelWidth) / 2);
            double y = Math.Round((pixelHeight - drawPixelHeight) / 2);
            rect = new Rect(x / scaleX, y / scaleY, drawPixelWidth / scaleX, drawPixelHeight / scaleY);
        }
        if (image is not null)
        {
            dc.DrawImage(image, rect);
        }
    }
}
