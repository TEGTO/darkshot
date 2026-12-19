using Darkshot.Annotations;
using Darkshot.Overlay;
using System.Drawing;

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
            Assert.That(bars.Vertical, Is.EqualTo(new Rectangle(906, 700 - (6 * Button), Button, 6 * Button)));
            Assert.That(bars.Horizontal, Is.EqualTo(new Rectangle(900 - (5 * Button), 706, 5 * Button, Button)));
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
    public void ToolsOf_EveryToolSitsOnExactlyOneButton()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var tool in Enum.GetValues<Tool>())
            {
                Assert.That(Toolbars.VerticalButtons.Count(b => Toolbars.ToolsOf(b).Contains(tool)), Is.EqualTo(1), tool.ToString());
                Assert.That(Toolbars.ToolsOf(Toolbars.ButtonOf(tool)), Does.Contain(tool));
            }

            Assert.That(Toolbars.ToolsOf(ToolbarButton.Copy), Is.Empty);
            Assert.That(Toolbars.IsGroup(ToolbarButton.Shapes), Is.True);
            Assert.That(Toolbars.IsGroup(ToolbarButton.Text), Is.False);
        }
    }

    [Test]
    public void FlyoutFor_GroupButton_RowLevelWithItOutsideTheBar()
    {
        var selection = Rectangle.FromLTRB(400, 300, 900, 700);
        var bars = Toolbars.Place(selection, Monitor, Button, Gap);

        var flyout = bars.FlyoutFor(ToolbarButton.Shapes, selection, Monitor, Gap);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(flyout, Is.EqualTo(new Rectangle(bars.Vertical.Right + Gap, bars.Area(ToolbarButton.Shapes).Y, 4 * Button, Button)));
            Assert.That(Toolbars.FlyoutHit(ToolbarButton.Shapes, flyout, new Point(flyout.X + (2 * Button) + 1, flyout.Y + 1), Button), Is.EqualTo(Tool.Ellipse));
        }
    }

    [Test]
    public void FlyoutFor_NoRoomRight_FlipsToTheSelectionSide()
    {
        var selection = Rectangle.FromLTRB(400, 300, 1840, 700);
        var bars = Toolbars.Place(selection, Monitor, Button, Gap);

        var flyout = bars.FlyoutFor(ToolbarButton.Lines, selection, Monitor, Gap);

        Assert.That(flyout.Right, Is.EqualTo(bars.Vertical.Left - Gap));
    }

    [Test]
    public void TooltipFor_VerticalButton_OutsideAwayFromSelection()
    {
        var selection = Rectangle.FromLTRB(400, 300, 900, 700);
        var bars = Toolbars.Place(selection, Monitor, Button, Gap);

        var tip = bars.TooltipFor(ToolbarButton.Lines, new Size(80, 20), selection, Monitor, Gap);

        Assert.That(tip.Left, Is.EqualTo(bars.Vertical.Right + Gap));
    }

    [Test]
    public void TooltipFor_NoRoomRight_FlipsLeft()
    {
        var selection = Rectangle.FromLTRB(400, 300, 1870, 700);
        var bars = Toolbars.Place(selection, Monitor, Button, Gap);

        var tip = bars.TooltipFor(ToolbarButton.Freehand, new Size(80, 20), selection, Monitor, Gap);

        Assert.That(tip.Right, Is.EqualTo(bars.Vertical.Left - Gap));
    }

    [Test]
    public void Icons_EveryToolAndAction_HasGlyphsInsideItsArea()
    {
        var area = new Rectangle(100, 100, Button, Button);

        using (Assert.EnterMultipleScope())
        {
            foreach (var tool in Enum.GetValues<Tool>())
            {
                var glyphs = ToolbarIcons.For(tool, area, 0xFFFFFF).ToList();
                Assert.That(glyphs, Is.Not.Empty, tool.ToString());
                Assert.That(glyphs.SelectMany(g => g.Points).All(p => area.Contains(p)), Is.True, tool.ToString());
            }

            foreach (var button in Enum.GetValues<ToolbarButton>().Where(b => b > ToolbarButton.Color))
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