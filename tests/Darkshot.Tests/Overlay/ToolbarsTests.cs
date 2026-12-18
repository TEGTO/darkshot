using System.Drawing;
using Darkshot.Annotations;
using Darkshot.Overlay;

namespace Darkshot.Tests.Overlay;

public sealed class ToolbarsTests
{
    private const int Button = 28;
    private const int Gap = 6;
    private static readonly Rectangle Monitor = new(0, 0, 1920, 1080);

    [Test]
    public void Place_Room_VerticalRightBottomAlignedHorizontalBelowRightAligned()
    {
        var selection = Rectangle.FromLTRB(400, 300, 900, 700);

        var bars = Toolbars.Place(selection, Monitor, Button, Gap);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(bars.Vertical, Is.EqualTo(new Rectangle(906, 700 - (7 * Button), Button, 7 * Button)));
            Assert.That(bars.Horizontal, Is.EqualTo(new Rectangle(900 - (4 * Button), 706, 4 * Button, Button)));
        }
    }

    [Test]
    public void Place_AtRightAndBottomEdges_FlipsToTheOtherSides()
    {
        var selection = Rectangle.FromLTRB(1500, 700, 1910, 1075);

        var bars = Toolbars.Place(selection, Monitor, Button, Gap);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(bars.Vertical.Right, Is.EqualTo(1500 - Gap), "left of the selection");
            Assert.That(bars.Horizontal.Bottom, Is.EqualTo(700 - Gap), "above the selection");
        }
    }

    [Test]
    public void Place_FullScreenSelection_GoesInsideAndStaysOnMonitor()
    {
        var bars = Toolbars.Place(Monitor, Monitor, Button, Gap);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Monitor.Contains(bars.Vertical), Is.True);
            Assert.That(Monitor.Contains(bars.Horizontal), Is.True);
            Assert.That(bars.Vertical.Right, Is.EqualTo(Monitor.Right - Gap));
            Assert.That(bars.Horizontal.Bottom, Is.EqualTo(Monitor.Bottom - Gap));
        }
    }

    [Test]
    public void HitTest_EachButtonArea_ReturnsThatButton()
    {
        var bars = Toolbars.Place(Rectangle.FromLTRB(400, 300, 900, 700), Monitor, Button, Gap);

        using (Assert.EnterMultipleScope())
        {
            foreach (var (button, area) in bars.Buttons())
            {
                Assert.That(bars.HitTest(new Point(area.X + 14, area.Y + 14)), Is.EqualTo(button));
            }

            Assert.That(bars.HitTest(new Point(500, 500)), Is.Null);
        }
    }

    [Test]
    public void Buttons_ToolButtons_MapBothWays()
    {
        foreach (var tool in Enum.GetValues<Tool>())
        {
            Assert.That(Toolbars.ToolOf(Toolbars.ButtonOf(tool)), Is.EqualTo(tool));
        }

        Assert.That(Toolbars.ToolOf(ToolbarButton.Copy), Is.Null);
    }

    [Test]
    public void TooltipFor_VerticalButton_OutsideAwayFromSelection()
    {
        var selection = Rectangle.FromLTRB(400, 300, 900, 700);
        var bars = Toolbars.Place(selection, Monitor, Button, Gap);

        var tip = bars.TooltipFor(ToolbarButton.Arrow, new Size(80, 20), selection, Monitor, Gap);

        Assert.That(tip.Left, Is.EqualTo(bars.Vertical.Right + Gap));
    }

    [Test]
    public void TooltipFor_NoRoomRight_FlipsLeft()
    {
        var selection = Rectangle.FromLTRB(400, 300, 1870, 700);
        var bars = Toolbars.Place(selection, Monitor, Button, Gap);

        var tip = bars.TooltipFor(ToolbarButton.Pen, new Size(80, 20), selection, Monitor, Gap);

        Assert.That(tip.Right, Is.EqualTo(bars.Vertical.Left - Gap));
    }

    [Test]
    public void Icons_EveryButtonButColor_HasGlyphsInsideItsArea()
    {
        var area = new Rectangle(100, 100, Button, Button);

        using (Assert.EnterMultipleScope())
        {
            foreach (var button in Enum.GetValues<ToolbarButton>().Where(b => b != ToolbarButton.Color))
            {
                var glyphs = ToolbarIcons.For(button, area, 0xFFFFFF).ToList();
                Assert.That(glyphs, Is.Not.Empty, button.ToString());
                Assert.That(glyphs.SelectMany(g => g.Points).All(p => area.Contains(p)), Is.True, button.ToString());
            }
        }
    }
}

file static class RectangleExtensions
{
    public static bool Contains(this Rectangle area, PointF point) =>
        point.X >= area.Left && point.X <= area.Right && point.Y >= area.Top && point.Y <= area.Bottom;
}