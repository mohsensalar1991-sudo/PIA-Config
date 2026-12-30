using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PiaConfig;

/// <summary>
/// Loads the embedded high-resolution country-flag-icons PNG for a server-list country code. Unknown or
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
        return Load(CodeFor(countryCode), 0);
    }

    /// <summary>
    /// Loads the flag decoded at the display's physical pixel width so High-DPI and 125%/150%
    /// Windows scaling draws a crisp, pixel-aligned image instead of resampling a downscaled cache.
    /// </summary>
    public static ImageSource? GetFlag(string? countryCode, int pixelWidth)
    {
        return Load(CodeFor(countryCode), Math.Clamp(pixelWidth, 8, 1024));
    }

    public static ImageSource? GetNeutral()
    {
        return Load(NeutralCode, 0);
    }

    private static ImageSource? Load(string name, int decodePixelWidth)
    {
        string cacheKey = decodePixelWidth > 0 ? name + "@" + decodePixelWidth : name;
        lock (CacheLock)
        {
            if (Cache.TryGetValue(cacheKey, out var cached)) return cached;
            ImageSource? loaded = null;
            try
            {
                var uri = new Uri("pack://application:,,,/PiaConfig;component/Flags/" + name + ".png", UriKind.Absolute);
                if (decodePixelWidth > 0)
                {
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.UriSource = uri;
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.DecodePixelWidth = decodePixelWidth;
                    bitmap.EndInit();
                    if (bitmap.CanFreeze) bitmap.Freeze();
                    loaded = bitmap;
                }
                else
                {
                    var frame = BitmapFrame.Create(uri, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    if (frame.CanFreeze) frame.Freeze();
                    loaded = frame;
                }
            }
            catch
            {
                loaded = null;
            }
            Cache[cacheKey] = loaded;
            return loaded;
        }
    }
}
