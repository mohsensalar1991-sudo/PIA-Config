using System.Runtime.InteropServices;
using Drawing = System.Drawing;

namespace PiaConfig;

public static class TrayIconFactory
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static Drawing.Icon Create(TrayVisualState state)
    {
        var bgColor = state switch
        {
            TrayVisualState.Connected => Drawing.Color.FromArgb(46, 125, 50),
            TrayVisualState.Busy => Drawing.Color.FromArgb(239, 108, 0),
            _ => Drawing.Color.FromArgb(84, 110, 122),
        };
        using var bmp = new Drawing.Bitmap(32, 32);
        using (var g = Drawing.Graphics.FromImage(bmp))
        {
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(bgColor);
            using var white = new Drawing.SolidBrush(Drawing.Color.White);
            using var pen = new Drawing.Pen(Drawing.Color.White, 3f);
            // simple padlock pictogram: shackle arc + body with a keyhole dot
            g.DrawArc(pen, 10, 6, 12, 12, 180, 180);
            g.FillRectangle(white, 8, 14, 16, 12);
            using var dot = new Drawing.SolidBrush(bgColor);
            g.FillEllipse(dot, 14, 18, 4, 4);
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
}
