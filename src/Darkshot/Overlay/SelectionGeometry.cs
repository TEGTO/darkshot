using System.Drawing;

namespace Darkshot.Overlay;

internal enum SelectionHandle
{
    None,
    Inside,
    Border, // the edge line itself: drags move the selection, like Lightshot; only the boxes resize
    TopLeft,
    Top,
    TopRight,
    Right,
    BottomRight,
    Bottom,
    BottomLeft,
    Left,
}

internal static class SelectionGeometry
{
    public static readonly SelectionHandle[] ResizeHandles =
    [
        SelectionHandle.TopLeft, SelectionHandle.Top, SelectionHandle.TopRight, SelectionHandle.Right,
        SelectionHandle.BottomRight, SelectionHandle.Bottom, SelectionHandle.BottomLeft, SelectionHandle.Left,
    ];

    // Right/Bottom are exclusive, so dragging from (10,10) to (10,10) is an empty 0×0 selection.
    public static Rectangle FromDrag(Point anchor, Point current, Rectangle bounds) =>
        Clamp(FromEdges(anchor.X, anchor.Y, current.X, current.Y), bounds);

    public static Point HandleCenter(Rectangle selection, SelectionHandle handle)
    {
        var midX = selection.X + (selection.Width / 2);
        var midY = selection.Y + (selection.Height / 2);
        return handle switch
        {
            SelectionHandle.TopLeft => new(selection.Left, selection.Top),
            SelectionHandle.Top => new(midX, selection.Top),
            SelectionHandle.TopRight => new(selection.Right, selection.Top),
            SelectionHandle.Right => new(selection.Right, midY),
            SelectionHandle.BottomRight => new(selection.Right, selection.Bottom),
            SelectionHandle.Bottom => new(midX, selection.Bottom),
            SelectionHandle.BottomLeft => new(selection.Left, selection.Bottom),
            SelectionHandle.Left => new(selection.Left, midY),
            _ => throw new ArgumentOutOfRangeException(nameof(handle), handle, null),
        };
    }

    // Handles win over the border and Inside so tiny selections stay resizable.
    public static SelectionHandle HitTest(Rectangle selection, Point point, int tolerance)
    {
        foreach (var handle in ResizeHandles)
        {
            var center = HandleCenter(selection, handle);
            if (Math.Abs(point.X - center.X) <= tolerance && Math.Abs(point.Y - center.Y) <= tolerance)
            {
                return handle;
            }
        }

        var band = Math.Max(2, tolerance / 2);
        if (Rectangle.Inflate(selection, band, band).Contains(point) && !Rectangle.Inflate(selection, -band, -band).Contains(point))
        {
            return SelectionHandle.Border;
        }

        return selection.Contains(point) ? SelectionHandle.Inside : SelectionHandle.None;
    }

    // The parts of a not covered by b, as up to four non-overlapping rectangles.
    public static IEnumerable<Rectangle> Subtract(Rectangle a, Rectangle b)
    {
        var overlap = Rectangle.Intersect(a, b);
        Rectangle[] parts = overlap.Width <= 0 || overlap.Height <= 0
            ? [a]
            :
            [
                Rectangle.FromLTRB(a.Left, a.Top, a.Right, overlap.Top),
                Rectangle.FromLTRB(a.Left, overlap.Bottom, a.Right, a.Bottom),
                Rectangle.FromLTRB(a.Left, overlap.Top, overlap.Left, overlap.Bottom),
                Rectangle.FromLTRB(overlap.Right, overlap.Top, a.Right, overlap.Bottom),
            ];
        return parts.Where(part => part is { Width: > 0, Height: > 0 });
    }

    // Dragging an edge past the opposite one flips the selection instead of collapsing it.
    public static Rectangle Resize(Rectangle start, SelectionHandle handle, Point point, Rectangle bounds)
    {
        int left = start.Left, top = start.Top, right = start.Right, bottom = start.Bottom;
        if (handle is SelectionHandle.Left or SelectionHandle.TopLeft or SelectionHandle.BottomLeft)
        {
            left = point.X;
        }

        if (handle is SelectionHandle.Right or SelectionHandle.TopRight or SelectionHandle.BottomRight)
        {
            right = point.X;
        }

        if (handle is SelectionHandle.Top or SelectionHandle.TopLeft or SelectionHandle.TopRight)
        {
            top = point.Y;
        }

        if (handle is SelectionHandle.Bottom or SelectionHandle.BottomLeft or SelectionHandle.BottomRight)
        {
            bottom = point.Y;
        }

        return Clamp(FromEdges(left, top, right, bottom), bounds);
    }

    // Keeps the size and slides along the edge instead of shrinking when pushed against it.
    public static Rectangle Move(Rectangle start, Size delta, Rectangle bounds)
    {
        var x = Math.Clamp(start.X + delta.Width, bounds.Left, Math.Max(bounds.Left, bounds.Right - start.Width));
        var y = Math.Clamp(start.Y + delta.Height, bounds.Top, Math.Max(bounds.Top, bounds.Bottom - start.Height));
        return new Rectangle(x, y, start.Width, start.Height);
    }

    public static Point Clamp(Point point, Rectangle bounds) =>
        new(Math.Clamp(point.X, bounds.Left, bounds.Right - 1), Math.Clamp(point.Y, bounds.Top, bounds.Bottom - 1));

    private static Rectangle Clamp(Rectangle rect, Rectangle bounds) => Rectangle.Intersect(rect, bounds);

    private static Rectangle FromEdges(int x1, int y1, int x2, int y2) =>
        Rectangle.FromLTRB(Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(x1, x2), Math.Max(y1, y2));
}