using System.Drawing;

namespace Darkshot.Overlay;

// Pixel sizes at 96 DPI; the renderer scales them once per overlay.
internal sealed record OverlayMetrics(int HandleSize, int Gap, int LoupeZoom, int LoupeCells, int LoupeInfoHeight, int ButtonSize)
{
    public static OverlayMetrics ForDpi(uint dpi)
    {
        int Scale(int value) => (int)Math.Round(value * dpi / 96.0);
        return new OverlayMetrics(Scale(7), Scale(6), 8, 15, Scale(38), Scale(28));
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
    public static Rectangle SelectionChrome(Rectangle selection, OverlayMetrics metrics)
    {
        var overhang = (metrics.HandleSize / 2) + 2;
        return Rectangle.Inflate(selection, overhang, overhang);
    }
}