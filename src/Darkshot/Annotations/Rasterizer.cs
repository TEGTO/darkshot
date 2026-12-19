using System.Buffers;
using System.Drawing;

namespace Darkshot.Annotations;

// A BGRA pixel buffer seen through screen coordinates: pixel (0, 0) sits at Origin, rows are Stride pixels apart.
// Background, laid out the same, is what lay there before any annotation: the eraser paints it back.
internal readonly ref struct Canvas
{
    public Canvas(Span<uint> pixels, int width, int height, int stride, Point origin, Rectangle clip, ReadOnlySpan<uint> background = default)
    {
        Pixels = pixels;
        Background = background;
        Stride = stride;
        Origin = origin;
        Clip = Rectangle.Intersect(clip, new Rectangle(origin, new Size(width, height)));
    }

    public Span<uint> Pixels { get; }

    public ReadOnlySpan<uint> Background { get; }

    public int Stride { get; }

    public Point Origin { get; }

    public Rectangle Clip { get; }
}

// Anti-aliased strokes without GDI+/Direct2D: each shape is turned into a coverage mask (max of its parts, so
// overlapping segments of a translucent marker don't darken), then blended once.
internal static class Rasterizer
{
    public static void Draw(Canvas canvas, Shape shape)
    {
        var area = Rectangle.Intersect(ShapeGeometry.Bounds(shape), canvas.Clip);
        if (area.IsEmpty || (shape.Tool == Tool.Eraser && canvas.Background.IsEmpty))
        {
            return;
        }

        var buffer = ArrayPool<byte>.Shared.Rent(area.Width * area.Height);
        try
        {
            var mask = new Mask(buffer.AsSpan(0, area.Width * area.Height), area);
            mask.Coverage.Clear();
            Fill(mask, shape);
            if (shape.Tool == Tool.Eraser)
            {
                Restore(canvas, mask);
            }
            else
            {
                Blend(canvas, mask, shape.Color, ShapeGeometry.Opacity(shape));
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static void Fill(Mask mask, Shape shape)
    {
        var points = shape.Points;
        var radius = ShapeGeometry.StrokeWidth(shape) / 2;
        switch (shape.Tool)
        {
            case Tool.Text:
                Text(mask, shape.Text!, points[0]);
                break;
            case Tool.Arrow:
                var (shaftEnd, head) = ShapeGeometry.ArrowHead(points[0], points[^1], shape.Width);
                Capsule(mask, points[0], shaftEnd, radius);
                Polygon(mask, head);
                break;
            case Tool.FilledRectangle when points.Count > 2:
                Polygon(mask, [.. points]); // the corners themselves (toolbar marks), convex
                break;
            case Tool.FilledRectangle:
                PointF p = points[0], q = points[^1];
                Polygon(mask, [p, new(q.X, p.Y), q, new(p.X, q.Y)]);
                break;
            case Tool.Ellipse:
                Polyline(mask, ShapeGeometry.EllipsePoints(points[0], points[^1]), radius);
                break;
            case Tool.Triangle:
                var corners = ShapeGeometry.TriangleCorners(points[0], points[^1]);
                Polyline(mask, [.. corners, corners[0]], radius);
                break;
            case Tool.Rectangle:
                PointF a = points[0], c = points[^1], b = new(c.X, a.Y), d = new(a.X, c.Y);
                Capsule(mask, a, b, radius);
                Capsule(mask, b, c, radius);
                Capsule(mask, c, d, radius);
                Capsule(mask, d, a, radius);
                break;
            default:
                // Pen, Marker, Eraser and Line are polylines; a single point (a click) is a dot.
                Polyline(mask, points, radius);
                break;
        }
    }

    private static void Polyline(Mask mask, IReadOnlyList<PointF> points, float radius)
    {
        for (var i = 0; i < points.Count; i++)
        {
            Capsule(mask, points[Math.Max(i - 1, 0)], points[i], radius);
        }
    }

    private static void Capsule(Mask mask, PointF a, PointF b, float radius)
    {
        var reach = radius + 1;
        var box = Rectangle.Intersect(mask.Area, Rectangle.FromLTRB(
            (int)MathF.Floor(MathF.Min(a.X, b.X) - reach), (int)MathF.Floor(MathF.Min(a.Y, b.Y) - reach),
            (int)MathF.Ceiling(MathF.Max(a.X, b.X) + reach), (int)MathF.Ceiling(MathF.Max(a.Y, b.Y) + reach)));
        float vx = b.X - a.X, vy = b.Y - a.Y;
        var lengthSquared = (vx * vx) + (vy * vy);
        for (var y = box.Top; y < box.Bottom; y++)
        {
            for (var x = box.Left; x < box.Right; x++)
            {
                float px = x + 0.5f - a.X, py = y + 0.5f - a.Y;
                var t = lengthSquared < 1e-6f ? 0 : Math.Clamp(((px * vx) + (py * vy)) / lengthSquared, 0, 1);
                float ex = px - (t * vx), ey = py - (t * vy);
                mask.Max(x, y, radius + 0.5f - MathF.Sqrt((ex * ex) + (ey * ey)));
            }
        }
    }

    // Convex polygons only (arrow heads): coverage from the distance to the nearest edge.
    private static void Polygon(Mask mask, PointF[] corners)
    {
        float signedArea = 0;
        for (var i = 0; i < corners.Length; i++)
        {
            var (p, q) = (corners[i], corners[(i + 1) % corners.Length]);
            signedArea += (p.X * q.Y) - (q.X * p.Y);
        }

        var orientation = signedArea >= 0 ? 1f : -1f;
        var box = Rectangle.Intersect(mask.Area, Rectangle.FromLTRB(
            (int)MathF.Floor(corners.Min(p => p.X)) - 1, (int)MathF.Floor(corners.Min(p => p.Y)) - 1,
            (int)MathF.Ceiling(corners.Max(p => p.X)) + 1, (int)MathF.Ceiling(corners.Max(p => p.Y)) + 1));
        for (var y = box.Top; y < box.Bottom; y++)
        {
            for (var x = box.Left; x < box.Right; x++)
            {
                var inside = float.MaxValue;
                for (var i = 0; i < corners.Length; i++)
                {
                    var (p, q) = (corners[i], corners[(i + 1) % corners.Length]);
                    float ex = q.X - p.X, ey = q.Y - p.Y;
                    var length = MathF.Max(MathF.Sqrt((ex * ex) + (ey * ey)), 0.001f);
                    var distance = orientation * ((ex * (y + 0.5f - p.Y)) - (ey * (x + 0.5f - p.X))) / length;
                    inside = MathF.Min(inside, distance);
                }

                mask.Max(x, y, inside + 0.5f);
            }
        }
    }

    private static void Text(Mask mask, TextMask text, PointF origin)
    {
        int left = (int)MathF.Floor(origin.X), top = (int)MathF.Floor(origin.Y);
        var box = Rectangle.Intersect(mask.Area, new Rectangle(left, top, text.Width, text.Height));
        for (var y = box.Top; y < box.Bottom; y++)
        {
            for (var x = box.Left; x < box.Right; x++)
            {
                mask.Max(x, y, text.Coverage[((y - top) * text.Width) + (x - left)] / 255f);
            }
        }
    }

    private static void Blend(Canvas canvas, Mask mask, uint color, float opacity)
    {
        int r = (int)(color >> 16) & 0xFF, g = (int)(color >> 8) & 0xFF, b = (int)color & 0xFF;
        var area = mask.Area;
        for (var y = area.Top; y < area.Bottom; y++)
        {
            var row = canvas.Pixels.Slice(((y - canvas.Origin.Y) * canvas.Stride) + (area.Left - canvas.Origin.X), area.Width);
            var coverage = mask.Coverage.Slice((y - area.Top) * area.Width, area.Width);
            for (var x = 0; x < row.Length; x++)
            {
                if (coverage[x] == 0)
                {
                    continue;
                }

                var a = (int)(coverage[x] * opacity); // 0–255
                var dst = row[x];
                row[x] = (dst & 0xFF000000)
                    | ((uint)Mix((int)(dst >> 16) & 0xFF, r, a) << 16)
                    | ((uint)Mix((int)(dst >> 8) & 0xFF, g, a) << 8)
                    | (uint)Mix((int)dst & 0xFF, b, a);
            }
        }
    }

    public static void Fill(Canvas canvas, Rectangle area, uint color, float opacity)
    {
        var box = Rectangle.Intersect(area, canvas.Clip);
        var a = (int)(opacity * 255);
        var solid = color | 0xFF000000;
        for (var y = box.Top; y < box.Bottom; y++)
        {
            var row = canvas.Pixels.Slice(((y - canvas.Origin.Y) * canvas.Stride) + (box.Left - canvas.Origin.X), box.Width);
            for (var x = 0; x < row.Length; x++)
            {
                row[x] = Mix(row[x], solid, a);
            }
        }
    }

    private static void Restore(Canvas canvas, Mask mask)
    {
        var area = mask.Area;
        for (var y = area.Top; y < area.Bottom; y++)
        {
            var start = ((y - canvas.Origin.Y) * canvas.Stride) + (area.Left - canvas.Origin.X);
            var row = canvas.Pixels.Slice(start, area.Width);
            var under = canvas.Background.Slice(start, area.Width);
            var coverage = mask.Coverage.Slice((y - area.Top) * area.Width, area.Width);
            for (var x = 0; x < row.Length; x++)
            {
                if (coverage[x] != 0)
                {
                    row[x] = Mix(row[x], under[x], coverage[x]);
                }
            }
        }
    }

    private static uint Mix(uint dst, uint src, int alpha) => (dst & 0xFF000000)
        | ((uint)Mix((int)(dst >> 16) & 0xFF, (int)(src >> 16) & 0xFF, alpha) << 16)
        | ((uint)Mix((int)(dst >> 8) & 0xFF, (int)(src >> 8) & 0xFF, alpha) << 8)
        | (uint)Mix((int)dst & 0xFF, (int)src & 0xFF, alpha);

    // All-positive form: exact at alpha 0 and 255 (a signed difference would truncate towards zero).
    private static int Mix(int dst, int src, int alpha) => ((dst * (255 - alpha)) + (src * alpha) + 127) / 255;

    private readonly ref struct Mask(Span<byte> coverage, Rectangle area)
    {
        public Span<byte> Coverage { get; } = coverage;

        public Rectangle Area { get; } = area;

        public void Max(int x, int y, float value)
        {
            if (value <= 0)
            {
                return;
            }

            var level = (byte)(MathF.Min(value, 1) * 255);
            ref var cell = ref Coverage[((y - Area.Top) * Area.Width) + (x - Area.Left)];
            if (level > cell)
            {
                cell = level;
            }
        }
    }
}