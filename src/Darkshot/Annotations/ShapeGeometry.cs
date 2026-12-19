using System.Drawing;

namespace Darkshot.Annotations;

internal static class ShapeGeometry
{
    private const float MarkerAlpha = 0.4f;
    // tan(22.5°): below this ratio a drag snaps to the axis, above it to the diagonal.
    private const float AxisSnap = 0.4142f;

    public static float StrokeWidth(Shape shape) => StrokeWidth(shape.Tool, shape.Width);

    // The marker and the eraser cover areas rather than draw lines, so they are 4× the width.
    public static float StrokeWidth(Tool tool, int width) => tool is Tool.Marker or Tool.Eraser ? width * 4f : width;

    public static float Opacity(Shape shape) => shape.Tool == Tool.Marker ? MarkerAlpha : 1f;

    public static int TextHeight(int width) => 10 + (width * 3);

    // sin(60°): an equilateral triangle's height per unit of side.
    private const float Equilateral = 0.8660254f;

    // Shift: lines and arrows snap to 45° steps, rectangles and ellipses become squares and circles, a triangle
    // becomes equilateral.
    public static Point Constrain(Tool tool, Point start, Point end)
    {
        int dx = end.X - start.X, dy = end.Y - start.Y;
        int ax = Math.Abs(dx), ay = Math.Abs(dy);
        if (tool == Tool.Triangle)
        {
            var height = (int)MathF.Round(ax * Equilateral);
            return new Point(end.X, start.Y + ((dy < 0 ? -1 : 1) * height));
        }

        if (tool is Tool.Rectangle or Tool.FilledRectangle or Tool.Ellipse)
        {
            var side = Math.Max(ax, ay);
            return new Point(start.X + (Math.Sign(dx) * side), start.Y + (Math.Sign(dy) * side));
        }

        if (tool is not (Tool.Line or Tool.Arrow))
        {
            return end;
        }

        if (ay < ax * AxisSnap)
        {
            return new Point(end.X, start.Y);
        }

        if (ax < ay * AxisSnap)
        {
            return new Point(start.X, end.Y);
        }

        var d = Math.Max(ax, ay);
        return new Point(start.X + (Math.Sign(dx) * d), start.Y + (Math.Sign(dy) * d));
    }

    // Corners of the triangle in the box from a to b.
    public static PointF[] TriangleCorners(PointF a, PointF b) =>
        [new((a.X + b.X) / 2, MathF.Min(a.Y, b.Y)), new(MathF.Max(a.X, b.X), MathF.Max(a.Y, b.Y)), new(MathF.Min(a.X, b.X), MathF.Max(a.Y, b.Y))];

    // The ellipse in the box from a to b as a closed polyline, finer for bigger ellipses so it never looks faceted.
    public static PointF[] EllipsePoints(PointF a, PointF b)
    {
        float cx = (a.X + b.X) / 2, cy = (a.Y + b.Y) / 2, rx = MathF.Abs(b.X - a.X) / 2, ry = MathF.Abs(b.Y - a.Y) / 2;
        var count = Math.Clamp((int)(MathF.Max(rx, ry) * 1.5f), 24, 360);
        var points = new PointF[count + 1];
        for (var i = 0; i <= count; i++)
        {
            var angle = i * 2 * MathF.PI / count;
            points[i] = new PointF(cx + (rx * MathF.Cos(angle)), cy + (ry * MathF.Sin(angle)));
        }

        return points;
    }

    public static (PointF ShaftEnd, PointF[] Head) ArrowHead(PointF start, PointF tip, float width)
    {
        var length = 6 + (width * 3);
        float dx = tip.X - start.X, dy = tip.Y - start.Y;
        var distance = MathF.Max(MathF.Sqrt((dx * dx) + (dy * dy)), 0.001f);
        float ux = dx / distance, uy = dy / distance;
        // Short arrows get a proportionally smaller head instead of one bigger than the arrow.
        length = MathF.Min(length, distance);
        var half = length * 0.5f;
        var back = new PointF(tip.X - (ux * length), tip.Y - (uy * length));
        PointF[] head = [tip, new(back.X - (uy * half), back.Y + (ux * half)), new(back.X + (uy * half), back.Y - (ux * half))];
        // The shaft stops inside the head so its round cap never pokes out of the tip.
        var shaftEnd = new PointF(tip.X - (ux * length * 0.7f), tip.Y - (uy * length * 0.7f));
        return (shaftEnd, head);
    }

    public static Rectangle Bounds(Shape shape)
    {
        if (shape.Text is { } text)
        {
            var origin = shape.Points[0];
            return new Rectangle((int)MathF.Floor(origin.X), (int)MathF.Floor(origin.Y), text.Width, text.Height);
        }

        if (shape.Points.Count == 0)
        {
            return Rectangle.Empty;
        }

        float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
        foreach (var p in shape.Points)
        {
            left = MathF.Min(left, p.X);
            top = MathF.Min(top, p.Y);
            right = MathF.Max(right, p.X);
            bottom = MathF.Max(bottom, p.Y);
        }

        var width = StrokeWidth(shape);
        // Anti-aliasing reaches half a pixel past the stroke; the arrow head is wider than the stroke.
        var pad = (shape.Tool == Tool.Arrow ? 6 + (width * 3) : width / 2) + 1;
        return Rectangle.FromLTRB(
            (int)MathF.Floor(left - pad), (int)MathF.Floor(top - pad),
            (int)MathF.Ceiling(right + pad), (int)MathF.Ceiling(bottom + pad));
    }
}