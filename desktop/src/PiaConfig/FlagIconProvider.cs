using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PiaConfig;

/// <summary>
/// Loads the embedded high-resolution flag-icons PNG for a server-list country code. Unknown or
/// malformed codes return the neutral placeholder icon instead of failing.
/// </summary>
public static class FlagIconProvider
{
    public const string NeutralCode = "neutral";
    private static readonly object CacheLock = new();
    private static readonly Dictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static string CodeFor(string? countryCode)
    {
        var code = (countryCode ?? "").Trim();
        return MainLogic.IsKnownCountryCode(code) ? code.ToUpperInvariant() : NeutralCode;
    }

    public static ImageSource? GetFlag(string? countryCode)
    {
        return Load(CodeFor(countryCode));
    }

    public static ImageSource? GetNeutral()
    {
        return Load(NeutralCode);
    }

    private static ImageSource? Load(string name)
    {
        lock (CacheLock)
        {
            if (Cache.TryGetValue(name, out var cached)) return cached;
            ImageSource? loaded = null;
            try
            {
                var uri = new Uri("pack://application:,,,/PiaConfig;component/Flags/" + name + ".png", UriKind.Absolute);
                var frame = BitmapFrame.Create(uri, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                if (frame.CanFreeze) frame.Freeze();
                loaded = frame;
            }
            catch
            {
                loaded = null;
            }
            Cache[name] = loaded;
            return loaded;
        }
    }
}
