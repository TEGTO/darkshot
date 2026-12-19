using System.Drawing;
using Darkshot.Annotations;

namespace Darkshot.Tests.Annotations;

public sealed class ShapeGeometryTests
{
    private static readonly Point Start = new(100, 100);

    [TestCase(150, 110, 150, 100)] // shallow: horizontal
    [TestCase(110, 40, 100, 40)]   // steep: vertical
    [TestCase(140, 130, 140, 140)] // near diagonal: 45°
    [TestCase(60, 135, 60, 140)]   // diagonal down-left
    public void Constrain_LineWithShift_SnapsTo45Degrees(int x, int y, int ex, int ey)
    {
        Assert.That(ShapeGeometry.Constrain(Tool.Line, Start, new Point(x, y)), Is.EqualTo(new Point(ex, ey)));
    }

    [Test]
    public void Constrain_Rectangle_BecomesSquareKeepingDirection()
    {
        Assert.That(ShapeGeometry.Constrain(Tool.Rectangle, Start, new Point(70, 150)), Is.EqualTo(new Point(50, 150)));
    }

    [Test]
    public void Constrain_Pen_IsUnchanged()
    {
        Assert.That(ShapeGeometry.Constrain(Tool.Pen, Start, new Point(123, 87)), Is.EqualTo(new Point(123, 87)));
    }

    [Test]
    public void Bounds_Stroke_IncludesHalfWidthAndAntiAliasing()
    {
        var shape = new Shape(Tool.Line, 0, 6, [new PointF(10, 10), new PointF(30, 10)]);

        Assert.That(ShapeGeometry.Bounds(shape), Is.EqualTo(Rectangle.FromLTRB(6, 6, 34, 14)));
    }

    [Test]
    public void Bounds_Marker_IsFourTimesWider()
    {
        var shape = new Shape(Tool.Marker, 0, 2, [new PointF(10, 10)]);

        Assert.That(ShapeGeometry.Bounds(shape), Is.EqualTo(Rectangle.FromLTRB(5, 5, 15, 15)));
    }

    [Test]
    public void Bounds_Text_IsMaskSizeAtOrigin()
    {
        var shape = new Shape(Tool.Text, 0, 3, [new PointF(7, 9)], new TextMask(30, 18, new byte[30 * 18]));

        Assert.That(ShapeGeometry.Bounds(shape), Is.EqualTo(new Rectangle(7, 9, 30, 18)));
    }

    [Test]
    public void ArrowHead_ShortArrow_HeadNoLongerThanArrow()
    {
        var (_, head) = ShapeGeometry.ArrowHead(new PointF(0, 0), new PointF(5, 0), 10);

        Assert.That(head.Min(p => p.X), Is.GreaterThanOrEqualTo(-0.01f));
    }

    [Test]
    public void Constrain_EllipseWithShift_BecomesACircle()
    {
        Assert.That(ShapeGeometry.Constrain(Tool.Ellipse, new Point(10, 10), new Point(40, 20)), Is.EqualTo(new Point(40, 40)));
    }

    [Test]
    public void Constrain_TriangleWithShift_BecomesEquilateral()
    {
        var end = ShapeGeometry.Constrain(Tool.Triangle, new Point(0, 100), new Point(100, 0));

        Assert.That(end, Is.EqualTo(new Point(100, 100 - 87)), "height = side × sin 60°, still dragged upwards");
    }

    [Test]
    public void TriangleCorners_ApexTopMiddleBaseAlongTheBottom()
    {
        var corners = ShapeGeometry.TriangleCorners(new PointF(40, 30), new PointF(0, 0));

        Assert.That(corners, Is.EqualTo(new PointF[] { new(20, 0), new(40, 30), new(0, 30) }));
    }

    [Test]
    public void EllipsePoints_ClosedAndOnTheEllipse()
    {
        var points = ShapeGeometry.EllipsePoints(new PointF(0, 0), new PointF(200, 100));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(points[0], Is.EqualTo(points[^1]).Using<PointF>((a, b) => MathF.Abs(a.X - b.X) < 0.01f && MathF.Abs(a.Y - b.Y) < 0.01f));
            Assert.That(points.All(p => MathF.Abs((MathF.Pow((p.X - 100) / 100, 2) + MathF.Pow((p.Y - 50) / 50, 2)) - 1) < 0.001f), Is.True);
        }
    }
}