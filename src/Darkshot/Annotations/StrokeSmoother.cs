using System.Drawing;

namespace Darkshot.Annotations;

// Turns raw mouse points into a smooth freehand line while it is drawn: points closer together than the spacing are
// averaged (hand tremor, whole-pixel steps), and a quadratic B-spline runs through the averages. Only the end of the
// line ever changes, so a move repaints a small area however long the stroke is.
internal sealed class StrokeSmoother(PointF start, float strokeWidth)
{
    private const float Tolerance = 0.05f; // px between the curve and the straight pieces it is drawn with

    // Wobble shows more on a wide stroke, which can't show fine detail anyway.
    private readonly float _spacing = MathF.Min(6 + (strokeWidth / 3), 20);
    private readonly List<PointF> _settled = [start];
    private PointF _control = start;
    private PointF _pointer = start;
    private SizeF _sum;
    private int _count;

    // The line so far, always reaching the pointer.
    public PointF[] Points
    {
        get
        {
            List<PointF> points = [.. _settled];
            AddCurve(points, _control, _pointer);
            return [.. points];
        }
    }

    // Returns points whose bounds cover everything that changed.
    public PointF[] Add(PointF point)
    {
        if (point == _pointer)
        {
            return [point];
        }

        PointF[] before = [_settled[^1], _control, _pointer];
        _pointer = point;
        _sum += new SizeF(point);
        _count++;
        if (Distance(point, _control) >= _spacing)
        {
            var next = new PointF(_sum.Width / _count, _sum.Height / _count);
            AddCurve(_settled, _control, new PointF((_control.X + next.X) / 2, (_control.Y + next.Y) / 2));
            _control = next;
            _sum = SizeF.Empty;
            _count = 0;
        }

        return [.. before, _control, _pointer];
    }

    private static void AddCurve(List<PointF> points, PointF control, PointF end)
    {
        var from = points[^1];
        float bendX = from.X - (2 * control.X) + end.X, bendY = from.Y - (2 * control.Y) + end.Y;
        var steps = Math.Max(1, (int)MathF.Ceiling(MathF.Sqrt(MathF.Sqrt((bendX * bendX) + (bendY * bendY)) / (4 * Tolerance))));
        for (var i = 1; i <= steps; i++)
        {
            float t = i / (float)steps, u = 1 - t;
            points.Add(new PointF(
                (u * u * from.X) + (2 * u * t * control.X) + (t * t * end.X),
                (u * u * from.Y) + (2 * u * t * control.Y) + (t * t * end.Y)));
        }
    }

    private static float Distance(PointF a, PointF b) => MathF.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));
}