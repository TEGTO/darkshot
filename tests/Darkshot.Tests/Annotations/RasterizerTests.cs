using Darkshot.Annotations;
using System.Drawing;

namespace Darkshot.Tests.Annotations;

public sealed class RasterizerTests
{
    private const int Size = 40;
    private const uint Background = 0xFF000000;
    private const uint Red = 0xFF0000;

    private readonly uint[] _pixels = new uint[Size * Size];

    [SetUp]
    public void SetUp() => Array.Fill(_pixels, Background);

    [Test]
    public void Draw_HorizontalLine_OpaqueOnStrokeUntouchedAway()
    {
        // A quarter pixel off the grid, so the stroke has partially covered edge rows.
        Draw(Line(Tool.Line, width: 4, new PointF(5, 20.25f), new PointF(35, 20.25f)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(At(20, 19), Is.EqualTo(0xFFFF0000), "centre of the stroke");
            Assert.That(At(20, 10), Is.EqualTo(Background), "far from the stroke");
            Assert.That(At(20, 22) & 0xFF0000, Is.InRange(0x010000u, 0xFE0000u), "edge pixel is anti-aliased");
        }
    }

    [Test]
    public void Draw_Marker_IsTranslucentAndOverlapsDoNotDarken()
    {
        // The stroke doubles back over itself: a per-segment blend would make the overlap darker.
        Draw(new Shape(Tool.Marker, Red, 2, [new PointF(5, 20), new PointF(30, 20), new PointF(10, 20)]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(At(20, 20) >> 16 & 0xFF, Is.EqualTo(0x66), "40% red over black");
            Assert.That(At(20, 20), Is.EqualTo(At(28, 20)), "single and overlapped parts look the same");
        }
    }

    [Test]
    public void Draw_Clip_LeavesPixelsOutsideAlone()
    {
        var canvas = new Canvas(_pixels, Size, Size, Size, Point.Empty, new Rectangle(0, 0, 20, Size));

        Rasterizer.Draw(canvas, Line(Tool.Line, 4, new PointF(5, 20), new PointF(35, 20)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(At(10, 20) & 0xFFFFFF, Is.EqualTo(Red));
            Assert.That(At(30, 20), Is.EqualTo(Background));
        }
    }

    [Test]
    public void Draw_Origin_MapsScreenCoordinatesIntoBuffer()
    {
        var canvas = new Canvas(_pixels, Size, Size, Size, new Point(100, 200), new Rectangle(100, 200, Size, Size));

        Rasterizer.Draw(canvas, Line(Tool.Line, 4, new PointF(105, 220), new PointF(135, 220)));

        Assert.That(At(20, 20) & 0xFFFFFF, Is.EqualTo(Red));
    }

    [Test]
    public void Draw_Arrow_FillsHeadWiderThanShaft()
    {
        Draw(Line(Tool.Arrow, 2, new PointF(2, 20), new PointF(38, 20)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(At(28, 23) & 0xFFFFFF, Is.EqualTo(Red), "inside the head, off the shaft axis");
            Assert.That(At(15, 23), Is.EqualTo(Background), "beside the thin shaft");
        }
    }

    [Test]
    public void Draw_Rectangle_OutlineOnly()
    {
        Draw(Line(Tool.Rectangle, 2, new PointF(5, 5), new PointF(35, 35)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(At(20, 5) & 0xFFFFFF, Is.EqualTo(Red), "top edge");
            Assert.That(At(35, 20) & 0xFFFFFF, Is.EqualTo(Red), "right edge");
            Assert.That(At(20, 20), Is.EqualTo(Background), "inside stays clear");
        }
    }

    [Test]
    public void Draw_Text_BlendsMaskCoverage()
    {
        var mask = new TextMask(2, 1, [255, 128]);

        Draw(new Shape(Tool.Text, 0xFFFFFF, 3, [new PointF(10, 10)], mask));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(At(10, 10), Is.EqualTo(0xFFFFFFFF));
            Assert.That(At(11, 10) & 0xFF, Is.EqualTo(0x80));
            Assert.That(At(12, 10), Is.EqualTo(Background));
        }
    }

    [Test]
    public void Draw_Click_LeavesADot()
    {
        Draw(new Shape(Tool.Pen, Red, 4, [new PointF(20, 20)]));

        Assert.That(At(20, 20) & 0xFFFFFF, Is.EqualTo(Red));
    }

    [Test]
    public void Draw_Eraser_RestoresTheBackgroundUnderItOnly()
    {
        var under = Enumerable.Repeat(0xFF00FF00u, Size * Size).ToArray();
        var canvas = new Canvas(_pixels, Size, Size, Size, Point.Empty, new Rectangle(0, 0, Size, Size), under);
        Rasterizer.Draw(canvas, Line(Tool.Line, width: 6, new PointF(5, 20), new PointF(35, 20)));

        Rasterizer.Draw(canvas, Line(Tool.Eraser, width: 2, new PointF(20, 10), new PointF(20, 30)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(At(20, 20), Is.EqualTo(0xFF00FF00), "rubbed out back to the screenshot");
            Assert.That(At(8, 20), Is.EqualTo(0xFFFF0000), "the rest of the line stays");
        }
    }

    [Test]
    public void Draw_EraserWithoutBackground_LeavesPixels()
    {
        Draw(Line(Tool.Line, width: 6, new PointF(5, 20), new PointF(35, 20)));

        Draw(Line(Tool.Eraser, width: 2, new PointF(20, 10), new PointF(20, 30)));

        Assert.That(At(20, 20), Is.EqualTo(0xFFFF0000));
    }

    [Test]
    public void Fill_BlendsTheRectangleOnly()
    {
        Rasterizer.Fill(new Canvas(_pixels, Size, Size, Size, Point.Empty, new Rectangle(0, 0, Size, Size)), new Rectangle(10, 10, 5, 5), Red, 0.5f);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(At(12, 12) >> 16 & 0xFF, Is.EqualTo(0x7F));
            Assert.That(At(20, 20), Is.EqualTo(Background));
        }
    }

    [Test]
    public void Draw_FilledRectangle_IsSolidInside()
    {
        Draw(Line(Tool.FilledRectangle, width: 1, new PointF(10, 10), new PointF(30, 25)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(At(20, 18), Is.EqualTo(0xFFFF0000));
            Assert.That(At(35, 18), Is.EqualTo(Background));
        }
    }

    [TestCase("Ellipse")]
    [TestCase("Triangle")]
    public void Draw_OutlineShape_EmptyInsideStrokedOnTheEdge(string tool)
    {
        Draw(Line(Enum.Parse<Tool>(tool), width: 2, new PointF(4, 4), new PointF(36, 36)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(At(20, 26), Is.EqualTo(Background), "hollow");
            Assert.That(At(20, 36) & 0xFF0000, Is.GreaterThan(0x800000u), "the bottom edge is drawn");
        }
    }

    private static Shape Line(Tool tool, int width, PointF from, PointF to) => new(tool, Red, width, [from, to]);

    private void Draw(Shape shape) =>
        Rasterizer.Draw(new Canvas(_pixels, Size, Size, Size, Point.Empty, new Rectangle(0, 0, Size, Size)), shape);

    private uint At(int x, int y) => _pixels[(y * Size) + x];
}