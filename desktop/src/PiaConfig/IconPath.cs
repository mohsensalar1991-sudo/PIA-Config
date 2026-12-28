using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PiaConfig;

/// <summary>Central line-icon shape used for every icon in the app. Never mirrored in RTL.</summary>
public sealed class IconPath : Shape
{
    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
        nameof(Data), typeof(Geometry), typeof(IconPath),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public Geometry? Data
    {
        get => (Geometry?)GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    protected override Geometry DefiningGeometry => Data ?? Geometry.Empty;

    public IconPath()
    {
        NoMirror.Apply(this);
        SnapsToDevicePixels = true;
    }
}
