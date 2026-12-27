using System.Runtime.InteropServices;
using Drawing = System.Drawing;

namespace PiaConfig;

/// <summary>
/// Builds the tray/app lock silhouette: ready and user-disconnected gray, connecting blinking orange,
/// connected green and error red.
/// </summary>
public static class TrayIconFactory
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    public static Drawing.Color StateColor(TrayVisualState state, bool alternate = false)
    {
        return state switch
        {
            TrayVisualState.Connected => Drawing.Color.FromArgb(59, 178, 124),
            TrayVisualState.Error => Drawing.Color.FromArgb(229, 107, 107),
            TrayVisualState.Busy => Drawing.Color.FromArgb(224, 138, 46),
            TrayVisualState.Connecting => alternate ? Drawing.Color.FromArgb(122, 72, 24) : Drawing.Color.FromArgb(245, 160, 62),
            TrayVisualState.Ready => Drawing.Color.FromArgb(141, 152, 173),
            TrayVisualState.Disconnected => Drawing.Color.FromArgb(141, 152, 173),
            _ => Drawing.Color.FromArgb(141, 152, 173),
        };
    }

    public static Drawing.Icon Create(TrayVisualState state, bool alternate = false)
    {
        using var bmp = RenderBitmap(state, alternate);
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

    public static System.Windows.Media.ImageSource? CreateImageSource(TrayVisualState state, bool alternate = false)
    {
        try
        {
            using var bmp = RenderBitmap(state, alternate);
            IntPtr hBitmap = bmp.GetHbitmap();
            try
            {
                var source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap,
                    IntPtr.Zero,
                    System.Windows.Int32Rect.Empty,
                    System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            finally
            {
                DeleteObject(hBitmap);
            }
        }
        catch
        {
            return null;
        }
    }

    public static Drawing.Bitmap RenderBitmap(TrayVisualState state, bool alternate = false)
    {
        var color = StateColor(state, alternate);
        var bmp = new Drawing.Bitmap(32, 32, Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Drawing.Graphics.FromImage(bmp);
        g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.InterpolationMode = Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = Drawing.Drawing2D.PixelOffsetMode.HighQuality;
        g.Clear(Drawing.Color.Transparent);
        DrawLock(g, color, 32f);
        return bmp;
    }

    private static void DrawLock(Drawing.Graphics g, Drawing.Color color, float size)
    {
        float s = size / 32f;
        using var pen = new Drawing.Pen(color, 4f * s) { StartCap = Drawing.Drawing2D.LineCap.Round, EndCap = Drawing.Drawing2D.LineCap.Round };
        g.DrawArc(pen, 8f * s, 3f * s, 16f * s, 20f * s, 180f, 180f);
        using var bodyPath = RoundedRect(6f * s, 13f * s, 20f * s, 15f * s, 3f * s);
        using var body = new Drawing.SolidBrush(color);
        g.FillPath(body, bodyPath);
        var mode = g.CompositingMode;
        g.CompositingMode = Drawing.Drawing2D.CompositingMode.SourceCopy;
        using var clear = new Drawing.SolidBrush(Drawing.Color.Transparent);
        g.FillEllipse(clear, 13.5f * s, 17f * s, 5f * s, 5f * s);
        g.FillRectangle(clear, 15f * s, 21f * s, 2f * s, 4f * s);
        g.CompositingMode = mode;
    }

    private static Drawing.Drawing2D.GraphicsPath RoundedRect(float x, float y, float w, float h, float r)
    {
        var path = new Drawing.Drawing2D.GraphicsPath();
        float d = r * 2f;
        path.AddArc(x, y, d, d, 180f, 90f);
        path.AddArc(x + w - d, y, d, d, 270f, 90f);
        path.AddArc(x + w - d, y + h - d, d, d, 0f, 90f);
        path.AddArc(x, y + h - d, d, d, 90f, 90f);
        path.CloseFigure();
        return path;
    }
}
