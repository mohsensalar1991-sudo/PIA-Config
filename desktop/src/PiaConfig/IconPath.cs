using System.Windows.Shapes;

namespace PiaConfig;

/// <summary>Central line-icon path used for every icon in the app. Never mirrored in RTL.</summary>
public sealed class IconPath : Path
{
    public IconPath()
    {
        NoMirror.Apply(this);
        SnapsToDevicePixels = true;
    }
}
