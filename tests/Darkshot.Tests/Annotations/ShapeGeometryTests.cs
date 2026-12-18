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
}