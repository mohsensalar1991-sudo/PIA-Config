using System.Runtime.InteropServices;
using Drawing = System.Drawing;

namespace PiaConfig;

/// <summary>
/// Builds the tray icon from the application icon and tints the whole icon with the current state
/// color: ready orange, connected green, user-disconnected gray, connecting blinking orange.
/// </summary>
public static class TrayIconFactory
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static Drawing.Color StateColor(TrayVisualState state, bool alternate = false)
    {
        return state switch
        {
            TrayVisualState.Connected => Drawing.Color.FromArgb(59, 178, 124),
            TrayVisualState.Ready => Drawing.Color.FromArgb(224, 138, 46),
            TrayVisualState.Connecting => alternate ? Drawing.Color.FromArgb(122, 72, 24) : Drawing.Color.FromArgb(245, 160, 62),
            TrayVisualState.Disconnected => Drawing.Color.FromArgb(141, 152, 173),
            _ => Drawing.Color.FromArgb(224, 138, 46),
        };
    }

    public static Drawing.Icon Create(TrayVisualState state, bool alternate = false)
    {
        var color = StateColor(state, alternate);
        using var bmp = new Drawing.Bitmap(32, 32, Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Drawing.Graphics.FromImage(bmp))
        {
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.InterpolationMode = Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            g.Clear(Drawing.Color.Transparent);
            bool drew = false;
            try
            {
                using var baseIcon = Drawing.Icon.ExtractAssociatedIcon(AppPaths.ExePath);
                if (baseIcon is not null)
                {
                    g.DrawIcon(baseIcon, new Drawing.Rectangle(0, 0, 32, 32));
                    drew = true;
                }
            }
            catch
            {
            }
            if (drew)
            {
                TintBitmap(bmp, color);
            }
            else
            {
                DrawFallback(g, color);
            }
        }
        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var tmp = Drawing.Icon.FromHandle(hIcon);
            return (Drawing.Icon)tmp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    private static void TintBitmap(Drawing.Bitmap bmp, Drawing.Color color)
    {
        var rect = new Drawing.Rectangle(0, 0, bmp.Width, bmp.Height);
        var data = bmp.LockBits(rect, Drawing.Imaging.ImageLockMode.ReadWrite, Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            int stride = Math.Abs(data.Stride);
            var bytes = new byte[stride * bmp.Height];
            Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
            for (int y = 0; y < bmp.Height; y++)
            {
                int row = y * stride;
                for (int x = 0; x < bmp.Width; x++)
                {
                    int i = row + x * 4;
                    byte alpha = bytes[i + 3];
                    if (alpha == 0) continue;
                    double lum = (0.114 * bytes[i] + 0.587 * bytes[i + 1] + 0.299 * bytes[i + 2]) / 255.0;
                    double factor = 0.68 + 0.32 * lum;
                    bytes[i] = (byte)Math.Min(255, (int)Math.Round(color.B * factor));
                    bytes[i + 1] = (byte)Math.Min(255, (int)Math.Round(color.G * factor));
                    bytes[i + 2] = (byte)Math.Min(255, (int)Math.Round(color.R * factor));
                }
            }
            Marshal.Copy(bytes, 0, data.Scan0, bytes.Length);
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }

    private static void DrawFallback(Drawing.Graphics g, Drawing.Color color)
    {
        using var bg = new Drawing.SolidBrush(color);
        using var border = new Drawing.Pen(Drawing.Color.FromArgb(14, 19, 29), 1.5f);
        g.FillRectangle(bg, 2, 2, 28, 28);
        g.DrawRectangle(border, 2, 2, 28, 28);
        using var key = new Drawing.SolidBrush(Drawing.Color.FromArgb(14, 19, 29));
        g.FillEllipse(key, 14, 11, 4, 4);
        g.FillRectangle(key, 15, 14, 2, 8);
    }
}
