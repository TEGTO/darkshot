using System.Drawing;
using Darkshot.Overlay;

namespace Darkshot.Tests.Overlay;

public sealed class SelectionGeometryTests
{
    private static readonly Rectangle Bounds = new(0, 0, 1000, 800);

    [Test]
    public void FromDrag_ReversedDrag_IsNormalised()
    {
        var rect = SelectionGeometry.FromDrag(new Point(300, 200), new Point(100, 50), Bounds);

        Assert.That(rect, Is.EqualTo(Rectangle.FromLTRB(100, 50, 300, 200)));
    }

    [Test]
    public void FromDrag_BeyondBounds_IsClamped()
    {
        var rect = SelectionGeometry.FromDrag(new Point(900, 700), new Point(1500, -40), Bounds);

        Assert.That(rect, Is.EqualTo(Rectangle.FromLTRB(900, 0, 1000, 700)));
    }

    [TestCase(100, 100, "TopLeft")]
    [TestCase(150, 100, "Top")]
    [TestCase(200, 100, "TopRight")]
    [TestCase(200, 150, "Right")]
    [TestCase(203, 197, "BottomRight")]
    [TestCase(150, 200, "Bottom")]
    [TestCase(100, 200, "BottomLeft")]
    [TestCase(97, 150, "Left")]
    [TestCase(150, 150, "Inside")]
    [TestCase(125, 103, "Inside")] // just past the border band
    [TestCase(125, 100, "Border")] // the top line between two boxes moves
    [TestCase(130, 201, "Border")]
    [TestCase(100, 130, "Border")]
    [TestCase(125, 96, "None")]
    [TestCase(50, 50, "None")]
    public void HitTest_Point_ReturnsHandle(int x, int y, string expected)
    {
        var selection = Rectangle.FromLTRB(100, 100, 200, 200);

        var hit = SelectionGeometry.HitTest(selection, new Point(x, y), tolerance: 4);

        Assert.That(hit.ToString(), Is.EqualTo(expected));
    }

    [Test]
    public void Subtract_Overlapping_ReturnsTheUncoveredStrips()
    {
        var parts = SelectionGeometry.Subtract(Rectangle.FromLTRB(0, 0, 100, 100), Rectangle.FromLTRB(10, 20, 100, 100)).ToArray();

        Assert.That(parts, Is.EquivalentTo(new[] { Rectangle.FromLTRB(0, 0, 100, 20), Rectangle.FromLTRB(0, 20, 10, 100) }));
    }

    [Test]
    public void Subtract_Disjoint_ReturnsTheWholeRectangle()
    {
        var a = Rectangle.FromLTRB(0, 0, 10, 10);

        Assert.That(SelectionGeometry.Subtract(a, Rectangle.FromLTRB(10, 0, 20, 10)), Is.EqualTo(new[] { a }));
    }

    [Test]
    public void HitTest_TinySelection_PrefersHandleOverInside()
    {
        var selection = new Rectangle(100, 100, 4, 4);

        Assert.That(SelectionGeometry.HitTest(selection, new Point(101, 101), tolerance: 4), Is.Not.EqualTo(SelectionHandle.Inside));
    }

    [Test]
    public void Resize_BottomRight_MovesOnlyThatCorner()
    {
        var start = Rectangle.FromLTRB(100, 100, 200, 200);

        var rect = SelectionGeometry.Resize(start, SelectionHandle.BottomRight, new Point(260, 230), Bounds);

        Assert.That(rect, Is.EqualTo(Rectangle.FromLTRB(100, 100, 260, 230)));
    }

    [Test]
    public void Resize_TopEdge_KeepsHorizontalEdges()
    {
        var start = Rectangle.FromLTRB(100, 100, 200, 200);

        var rect = SelectionGeometry.Resize(start, SelectionHandle.Top, new Point(999, 40), Bounds);

        Assert.That(rect, Is.EqualTo(Rectangle.FromLTRB(100, 40, 200, 200)));
    }

    [Test]
    public void Resize_LeftDraggedPastRight_Flips()
    {
        var start = Rectangle.FromLTRB(100, 100, 200, 200);

        var rect = SelectionGeometry.Resize(start, SelectionHandle.Left, new Point(250, 150), Bounds);

        Assert.That(rect, Is.EqualTo(Rectangle.FromLTRB(200, 100, 250, 200)));
    }

    [Test]
    public void Resize_OutsideBounds_IsClamped()
    {
        var start = Rectangle.FromLTRB(100, 100, 200, 200);

        var rect = SelectionGeometry.Resize(start, SelectionHandle.TopLeft, new Point(-50, -50), Bounds);

        Assert.That(rect, Is.EqualTo(Rectangle.FromLTRB(0, 0, 200, 200)));
    }

    [Test]
    public void Move_PastEdge_KeepsSizeAndStopsAtEdge()
    {
        var start = new Rectangle(900, 700, 80, 60);

        var rect = SelectionGeometry.Move(start, new Size(500, 500), Bounds);

        Assert.That(rect, Is.EqualTo(new Rectangle(920, 740, 80, 60)));
    }

    [Test]
    public void Move_NegativeDelta_StopsAtOrigin()
    {
        var rect = SelectionGeometry.Move(new Rectangle(10, 10, 50, 50), new Size(-100, -100), Bounds);

        Assert.That(rect.Location, Is.EqualTo(Point.Empty));
    }

    [Test]
    public void Clamp_PointOutside_LandsOnLastPixel()
    {
        Assert.That(SelectionGeometry.Clamp(new Point(5000, -3), Bounds), Is.EqualTo(new Point(999, 0)));
    }
}