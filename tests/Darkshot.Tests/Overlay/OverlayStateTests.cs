using System.Drawing;
using Darkshot.Overlay;

namespace Darkshot.Tests.Overlay;

public sealed class OverlayStateTests
{
    private static OverlayState NewState() => new(new Rectangle(0, 0, 1000, 800), handleTolerance: 4);

    private static OverlayState WithSelection(Rectangle selection)
    {
        var state = NewState();
        state.MouseDown(selection.Location);
        state.MouseUp(new Point(selection.Right, selection.Bottom));
        return state;
    }

    [Test]
    public void Drag_FromIdle_CreatesSelection()
    {
        var state = NewState();

        state.MouseDown(new Point(100, 100));
        state.MouseMove(new Point(150, 140));
        var whileDragging = state.Mode;
        state.MouseUp(new Point(200, 180));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(whileDragging, Is.EqualTo(OverlayMode.Creating));
            Assert.That(state.Mode, Is.EqualTo(OverlayMode.Selected));
            Assert.That(state.Selection, Is.EqualTo(Rectangle.FromLTRB(100, 100, 200, 180)));
        }
    }

    [Test]
    public void Click_WithoutDrag_LeavesNoSelection()
    {
        var state = NewState();

        state.MouseDown(new Point(100, 100));
        state.MouseUp(new Point(100, 100));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(state.Selection, Is.Null);
            Assert.That(state.Mode, Is.EqualTo(OverlayMode.Idle));
        }
    }

    [Test]
    public void MouseUp_WhileIdle_DoesNothing()
    {
        var state = NewState();

        state.MouseUp(new Point(10, 10));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(state.Selection, Is.Null);
            Assert.That(state.Mode, Is.EqualTo(OverlayMode.Idle));
        }
    }

    [Test]
    public void Drag_InsideSelection_MovesIt()
    {
        var state = WithSelection(Rectangle.FromLTRB(100, 100, 200, 200));

        state.MouseDown(new Point(150, 150));
        var whileDragging = state.Mode;
        state.MouseUp(new Point(170, 130));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(whileDragging, Is.EqualTo(OverlayMode.Moving));
            Assert.That(state.Selection, Is.EqualTo(Rectangle.FromLTRB(120, 80, 220, 180)));
        }
    }

    [Test]
    public void Drag_Handle_ResizesSelection()
    {
        var state = WithSelection(Rectangle.FromLTRB(100, 100, 200, 200));

        state.MouseDown(new Point(200, 200));
        var whileDragging = state.Mode;
        state.MouseUp(new Point(300, 250));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(whileDragging, Is.EqualTo(OverlayMode.Resizing));
            Assert.That(state.Selection, Is.EqualTo(Rectangle.FromLTRB(100, 100, 300, 250)));
        }
    }

    [Test]
    public void Drag_OutsideSelection_StartsNewOne()
    {
        var state = WithSelection(Rectangle.FromLTRB(100, 100, 200, 200));

        state.MouseDown(new Point(500, 500));
        state.MouseUp(new Point(600, 550));

        Assert.That(state.Selection, Is.EqualTo(Rectangle.FromLTRB(500, 500, 600, 550)));
    }

    [Test]
    public void Escape_WithSelection_ClosesAtOnce()
    {
        var state = WithSelection(Rectangle.FromLTRB(100, 100, 200, 200));

        Assert.That(state.KeyDown(OverlayKey.Escape, shift: false), Is.EqualTo(OverlayAction.Close));
    }

    [Test]
    public void Cancel_WithSelection_ClearsThenCloses()
    {
        var state = WithSelection(Rectangle.FromLTRB(100, 100, 200, 200));

        var first = state.Cancel();
        var second = state.Cancel();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EqualTo(OverlayAction.None), "right-click first clears");
            Assert.That(state.Selection, Is.Null);
            Assert.That(second, Is.EqualTo(OverlayAction.Close));
        }
    }

    [Test]
    public void MouseDown_OnBorder_MovesTheSelection()
    {
        var state = WithSelection(Rectangle.FromLTRB(100, 100, 200, 200));

        state.MouseDown(new Point(130, 100));
        state.MouseMove(new Point(150, 120));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(state.Mode, Is.EqualTo(OverlayMode.Moving));
            Assert.That(state.Selection, Is.EqualTo(Rectangle.FromLTRB(120, 120, 220, 220)));
        }
    }

    [Test]
    public void Cancel_WithoutSelection_Closes()
    {
        Assert.That(NewState().Cancel(), Is.EqualTo(OverlayAction.Close));
    }

    [Test]
    public void Enter_WithSelection_Copies()
    {
        var state = WithSelection(Rectangle.FromLTRB(100, 100, 200, 200));

        Assert.That(state.KeyDown(OverlayKey.Enter, shift: false), Is.EqualTo(OverlayAction.Copy));
    }

    [TestCase("C", true, "Copy")]
    [TestCase("S", true, "Save")]
    [TestCase("C", false, "None")]
    [TestCase("S", false, "None")]
    public void Shortcut_WithSelection_MapsToAction(string key, bool ctrl, string expected)
    {
        var state = WithSelection(Rectangle.FromLTRB(100, 100, 200, 200));

        var action = state.KeyDown(Enum.Parse<OverlayKey>(key), shift: false, ctrl);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(action.ToString(), Is.EqualTo(expected));
            Assert.That(state.Selection, Is.EqualTo(Rectangle.FromLTRB(100, 100, 200, 200)), "letter keys must not nudge");
        }
    }

    [Test]
    public void Enter_WithoutSelection_DoesNothing()
    {
        Assert.That(NewState().KeyDown(OverlayKey.Enter, shift: false), Is.EqualTo(OverlayAction.None));
    }

    [TestCase("Left", false, -1, 0)]
    [TestCase("Right", false, 1, 0)]
    [TestCase("Up", false, 0, -1)]
    [TestCase("Down", false, 0, 1)]
    [TestCase("Left", true, -10, 0)]
    [TestCase("Down", true, 0, 10)]
    public void Arrow_WithSelection_Nudges(string key, bool shift, int dx, int dy)
    {
        var state = WithSelection(Rectangle.FromLTRB(100, 100, 200, 200));

        state.KeyDown(Enum.Parse<OverlayKey>(key), shift);

        Assert.That(state.Selection!.Value.Location, Is.EqualTo(new Point(100 + dx, 100 + dy)));
    }

    [Test]
    public void DoubleClick_InsideSelection_Copies()
    {
        var state = WithSelection(Rectangle.FromLTRB(100, 100, 200, 200));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(state.DoubleClick(new Point(150, 150)), Is.EqualTo(OverlayAction.Copy));
            Assert.That(state.DoubleClick(new Point(500, 500)), Is.EqualTo(OverlayAction.None));
        }
    }

    [Test]
    public void ShowLoupe_OnlyWhilePlacingEdges()
    {
        var state = NewState();
        var idle = state.ShowLoupe;
        state.MouseDown(new Point(100, 100));
        var creating = state.ShowLoupe;
        state.MouseUp(new Point(200, 200));
        var selected = state.ShowLoupe;
        state.MouseDown(new Point(200, 200));
        var resizing = state.ShowLoupe;
        state.MouseUp(new Point(220, 220));
        state.MouseDown(new Point(150, 150));
        var moving = state.ShowLoupe;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(idle, Is.True);
            Assert.That(creating, Is.True);
            Assert.That(selected, Is.False);
            Assert.That(resizing, Is.True);
            Assert.That(moving, Is.False);
        }
    }

    [Test]
    public void MouseMove_OutsideBounds_ClampsCursor()
    {
        var state = NewState();

        state.MouseMove(new Point(-20, 5000));

        Assert.That(state.Cursor, Is.EqualTo(new Point(0, 799)));
    }

    [Test]
    public void Select_Area_IsSelectedAndClipped()
    {
        var state = NewState();

        state.Select(new Rectangle(900, 700, 300, 300));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(state.Selection, Is.EqualTo(Rectangle.FromLTRB(900, 700, 1000, 800)));
            Assert.That(state.Mode, Is.EqualTo(OverlayMode.Selected));
        }
    }

    [Test]
    public void Select_OutsideBounds_KeepsIdle()
    {
        var state = NewState();

        state.Select(new Rectangle(2000, 2000, 50, 50));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(state.Selection, Is.Null);
            Assert.That(state.Mode, Is.EqualTo(OverlayMode.Idle));
        }
    }
}