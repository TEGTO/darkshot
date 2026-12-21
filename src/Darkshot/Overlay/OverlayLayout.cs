using System.Drawing;

namespace Darkshot.Overlay;

// Pixel sizes at 96 DPI; the renderer scales them once per overlay.
// HandleGrab, the area that grabs a handle, stays smaller than the drawn handle so drawing near a corner still draws.
internal sealed record OverlayMetrics(
    int HandleSize, int Gap, int LoupeZoom, int LoupeCells, int LoupeInfoHeight, int ButtonSize, int Border = 2, int Dash = 4, int DashGap = 3, bool LoupeEnabled = true, int HandleGrab = 7)
{
    public const int MinLoupeSide = 100;

    // The loupe is sized in physical pixels: zoom is screen pixels to loupe pixels, so DPI scaling would blur it.
    // An odd cell count keeps the cursor's pixel in the middle; the floor keeps "-1920, 1080" readable below it.
    public static OverlayMetrics ForDpi(uint dpi, int loupeZoom = 8, int loupeSize = 120, bool loupeEnabled = true)
    {
        int Scale(int value) => (int)Math.Round(value * dpi / 96.0);
        var side = Math.Max(loupeSize, Scale(MinLoupeSide));
        var cells = ((side + loupeZoom - 1) / loupeZoom) | 1;
        return new OverlayMetrics(Scale(9), Scale(6), loupeZoom, cells, Scale(38), Scale(28), Scale(2), Scale(4), Scale(3), loupeEnabled, Scale(7));
    }

    public int LoupeSide => LoupeZoom * LoupeCells;

    public Size LoupeSize => new(LoupeSide, LoupeSide + LoupeInfoHeight);
}

// Where the selection chrome goes. Shared by painting and invalidation so they always agree.
internal static class OverlayLayout
{
    // Above the selection's top-left corner; inside it when there is no room above.
    public static Rectangle SizeLabel(Rectangle selection, Size label, Rectangle bounds, int gap)
    {
        var y = selection.Top - gap - label.Height;
        if (y < bounds.Top)
        {
            y = selection.Top + gap;
        }

        var x = Math.Clamp(selection.Left, bounds.Left, Math.Max(bounds.Left, bounds.Right - label.Width));
        return new Rectangle(new Point(x, y), label);
    }

    // Bottom-right of the cursor, flipped to the other side at monitor edges so it never spans monitors.
    public static Rectangle Loupe(Point cursor, Rectangle monitor, Size size, int gap)
    {
        var x = cursor.X + gap;
        if (x + size.Width > monitor.Right)
        {
            x = cursor.X - gap - size.Width;
        }

        var y = cursor.Y + gap;
        if (y + size.Height > monitor.Bottom)
        {
            y = cursor.Y - gap - size.Height;
        }

        return new Rectangle(Math.Max(x, monitor.Left), Math.Max(y, monitor.Top), size.Width, size.Height);
    }

    // Selection plus the border and handles that overhang its edges.
    // A ring just outside the selection. Each edge starts and ends with a dash, so the corners read solid.
    public static IEnumerable<Rectangle> BorderDashes(Rectangle selection, OverlayMetrics metrics)
    {
        var (width, dash, step) = (metrics.Border, metrics.Dash, metrics.Dash + metrics.DashGap);
        var outer = Rectangle.Inflate(selection, width, width);
        foreach (var x in Starts(outer.Left, outer.Width, dash, step))
        {
            yield return new Rectangle(x, outer.Top, Math.Min(dash, outer.Right - x), width);
            yield return new Rectangle(x, outer.Bottom - width, Math.Min(dash, outer.Right - x), width);
        }

        foreach (var y in Starts(outer.Top, outer.Height, dash, step))
        {
            yield return new Rectangle(outer.Left, y, width, Math.Min(dash, outer.Bottom - y));
            yield return new Rectangle(outer.Right - width, y, width, Math.Min(dash, outer.Bottom - y));
        }
    }

    // Under the anchor, centred, or above it at the bottom of the monitor.
    public static Rectangle Below(Rectangle anchor, Size size, Rectangle monitor, int gap)
    {
        var y = anchor.Bottom + gap + size.Height > monitor.Bottom ? anchor.Top - gap - size.Height : anchor.Bottom + gap;
        var x = Math.Clamp(anchor.Left + ((anchor.Width - size.Width) / 2), monitor.Left, Math.Max(monitor.Left, monitor.Right - size.Width));
        return new Rectangle(x, y, size.Width, size.Height);
    }

    // The brush circle's paint area. The ring runs just outside the stroke, so what is inside it is exactly what a click
    // paints; the 3 px on each side hold the ring, its outline and a spare pixel.
    public static Rectangle Brush(Point cursor, float strokeWidth)
    {
        var width = (int)MathF.Round(strokeWidth);
        return Rectangle.Inflate(new Rectangle(cursor.X - (width / 2), cursor.Y - (width / 2), width, width), 3, 3);
    }

    public static Rectangle SelectionChrome(Rectangle selection, OverlayMetrics metrics)
    {
        var overhang = (metrics.HandleSize / 2) + 2;
        return Rectangle.Inflate(selection, overhang, overhang);
    }

    private static IEnumerable<int> Starts(int start, int length, int dash, int step)
    {
        for (var offset = 0; offset < length - dash; offset += step)
        {
            yield return start + offset;
        }

        yield return start + Math.Max(0, length - dash);
    }
}