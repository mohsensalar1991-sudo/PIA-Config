using System.Runtime.InteropServices;
using Drawing = System.Drawing;

namespace PiaConfig;

/// <summary>
/// Builds the tray icon from the application icon (same artwork everywhere) and overlays a small
/// status dot: green connected, orange busy, gray disconnected.
/// </summary>
public static class TrayIconFactory
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static Drawing.Icon Create(TrayVisualState state)
    {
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
            if (!drew)
            {
                DrawFallback(g);
            }
            var dotColor = state switch
            {
                TrayVisualState.Connected => Drawing.Color.FromArgb(59, 178, 124),
                TrayVisualState.Busy => Drawing.Color.FromArgb(224, 138, 46),
                _ => Drawing.Color.FromArgb(141, 152, 173),
            };
            using var ring = new Drawing.SolidBrush(Drawing.Color.FromArgb(14, 19, 29));
            using var dot = new Drawing.SolidBrush(dotColor);
            g.FillEllipse(ring, 17, 17, 15, 15);
            g.FillEllipse(dot, 19.5f, 19.5f, 10f, 10f);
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

    private static void DrawFallback(Drawing.Graphics g)
    {
        using var bg = new Drawing.SolidBrush(Drawing.Color.FromArgb(14, 19, 29));
        using var border = new Drawing.Pen(Drawing.Color.FromArgb(42, 51, 70), 1.5f);
        g.FillRectangle(bg, 2, 2, 28, 28);
        g.DrawRectangle(border, 2, 2, 28, 28);
        using var shield = new Drawing.SolidBrush(Drawing.Color.FromArgb(224, 138, 46));
        var points = new[]
        {
            new Drawing.PointF(10, 11),
            new Drawing.PointF(16, 8),
            new Drawing.PointF(22, 11),
            new Drawing.PointF(22, 17),
            new Drawing.PointF(16, 25),
            new Drawing.PointF(10, 17),
        };
        g.FillPolygon(shield, points);
        using var key = new Drawing.SolidBrush(Drawing.Color.FromArgb(14, 19, 29));
        g.FillEllipse(key, 14, 13, 4, 4);
        g.FillRectangle(key, 15, 16, 2, 5);
    }
}
