using System.Drawing;
using Darkshot.Annotations;
using Darkshot.Overlay;

namespace Darkshot.Tests.Overlay;

public sealed class OverlaySessionTests
{
    private static readonly Rectangle Monitor = new(0, 0, 1920, 1080);
    private static readonly Rectangle Selected = Rectangle.FromLTRB(400, 300, 900, 700);

    private OverlaySession _session = null!;

    [SetUp]
    public void SetUp()
    {
        var editor = new AnnotationEditor(new AnnotationStyle(), (text, height) => new TextMask(text.Length * 10, height, new byte[text.Length * 10 * height]));
        _session = new OverlaySession(new OverlayState(Monitor, 7), editor, OverlayMetrics.ForDpi(96), _ => Monitor);
        _session.MouseDown(Selected.Location);
        _session.MouseUp(new Point(Selected.Right, Selected.Bottom), shift: false);
    }

    [Test]
    public void Toolbars_OnlyWhileSelected()
    {
        var shown = _session.Toolbars;
        _session.MouseDown(new Point(450, 450)); // starts moving the selection

        using (Assert.EnterMultipleScope())
        {
            Assert.That(shown, Is.Not.Null);
            Assert.That(_session.Toolbars, Is.Null);
        }
    }

    [TestCase("P", "Pen")]
    [TestCase("A", "Arrow")]
    [TestCase("T", "Text")]
    public void KeyDown_ToolLetter_TogglesTool(string key, string tool)
    {
        _session.KeyDown(Enum.Parse<OverlayKey>(key), shift: false, ctrl: false);
        var picked = _session.Editor.Tool;
        _session.KeyDown(Enum.Parse<OverlayKey>(key), shift: false, ctrl: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(picked.ToString(), Is.EqualTo(tool));
            Assert.That(_session.Editor.Tool, Is.Null, "pressing it again goes back to moving the selection");
        }
    }

    [Test]
    public void Drag_WithToolInsideSelection_DrawsInsteadOfMoving()
    {
        _session.KeyDown(OverlayKey.R, shift: false, ctrl: false);

        _session.MouseDown(new Point(450, 450));
        _session.MouseMove(new Point(550, 550), shift: false);
        _session.MouseUp(new Point(560, 560), shift: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_session.State.Selection, Is.EqualTo(Selected));
            Assert.That(_session.Editor.Shapes, Has.Count.EqualTo(1));
        }
    }

    [Test]
    public void Drag_WithToolOnHandle_StillResizes()
    {
        _session.KeyDown(OverlayKey.P, shift: false, ctrl: false);

        _session.MouseDown(new Point(Selected.Right, Selected.Bottom));
        _session.MouseMove(new Point(1000, 800), shift: false);
        _session.MouseUp(new Point(1000, 800), shift: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_session.State.Selection, Is.EqualTo(Rectangle.FromLTRB(400, 300, 1000, 800)));
            Assert.That(_session.Editor.Shapes, Is.Empty);
        }
    }

    [TestCase("Copy", "Copy")]
    [TestCase("Save", "Save")]
    [TestCase("Close", "Close")]
    [TestCase("Pin", "Pin")]
    public void MouseDown_ActionButton_FinishesWithAction(string button, string action)
    {
        var area = _session.Toolbars!.Area(Enum.Parse<ToolbarButton>(button));

        var result = _session.MouseDown(new Point(area.X + 5, area.Y + 5));

        Assert.That(result.Action.ToString(), Is.EqualTo(action));
    }

    [Test]
    public void MouseDown_ColorButton_AsksForColor()
    {
        var area = _session.Toolbars!.Area(ToolbarButton.Color);

        Assert.That(_session.MouseDown(new Point(area.X + 5, area.Y + 5)).PickColor, Is.True);
    }

    [Test]
    public void Typing_LettersGoToTextNotTools()
    {
        StartTyping();

        _session.KeyDown(OverlayKey.P, shift: false, ctrl: false);
        _session.Char('p');

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_session.Editor.Tool, Is.EqualTo(Tool.Text));
            Assert.That(_session.Editor.Current!.Text!.Width, Is.EqualTo(10));
        }
    }

    [Test]
    public void Typing_Escape_ClosesTheOverlay()
    {
        StartTyping();
        _session.Char('x');

        Assert.That(_session.KeyDown(OverlayKey.Escape, shift: false, ctrl: false).Action, Is.EqualTo(OverlayAction.Close));
    }

    [Test]
    public void MouseDown_ToolOutsideSelection_DrawsInsteadOfSelecting()
    {
        _session.KeyDown(OverlayKey.P, shift: false, ctrl: false);

        var result = _session.MouseDown(new Point(100, 100));
        _session.MouseMove(new Point(450, 450), shift: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Dirty, Is.Not.Null, "a stroke started");
            Assert.That(_session.Editor.IsDrawing, Is.True);
            Assert.That(_session.State.Selection, Is.EqualTo(Selected), "the selection stays");
        }
    }

    [Test]
    public void IsDrawingArea_ToolOnBorderOrHandle_IsFalse()
    {
        _session.KeyDown(OverlayKey.P, shift: false, ctrl: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_session.IsDrawingArea(new Point(600, 300)), Is.False, "top border moves");
            Assert.That(_session.IsDrawingArea(Selected.Location), Is.False, "corner box resizes");
            Assert.That(_session.IsDrawingArea(new Point(600, 500)), Is.True);
            Assert.That(_session.IsDrawingArea(new Point(50, 50)), Is.True, "outside the selection too");
        }
    }

    [Test]
    public void Typing_CtrlC_CommitsTextThenCopies()
    {
        StartTyping();
        _session.Char('x');

        var result = _session.KeyDown(OverlayKey.C, shift: false, ctrl: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Action, Is.EqualTo(OverlayAction.Copy));
            Assert.That(_session.Editor.Shapes, Has.Count.EqualTo(1));
        }
    }

    [Test]
    public void Typing_RightClick_CancelsText()
    {
        StartTyping();

        var result = _session.RightClick();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Action, Is.EqualTo(OverlayAction.None));
            Assert.That(_session.Editor.IsTyping, Is.False);
        }
    }

    [Test]
    public void RightClick_NotTyping_OpensTheMenu()
    {
        Assert.That(_session.RightClick().ShowMenu, Is.True);
    }

    [Test]
    public void Typing_RightClick_DoesNotOpenTheMenu()
    {
        StartTyping();

        Assert.That(_session.RightClick().ShowMenu, Is.False);
    }

    [Test]
    public void CanRun_WithoutSelection_OnlySelectFullscreenAndCancel()
    {
        _session.KeyDown(OverlayKey.Delete, shift: false, ctrl: false);

        var enabled = Enum.GetValues<OverlayCommand>().Where(_session.CanRun);

        Assert.That(enabled, Is.EqualTo(new[] { OverlayCommand.SelectFullscreen, OverlayCommand.Cancel }));
    }

    [Test]
    public void CanRun_WithSelection_Everything()
    {
        Assert.That(Enum.GetValues<OverlayCommand>().All(_session.CanRun), Is.True);
    }

    [TestCase("Copy", "Copy")]
    [TestCase("Save", "Save")]
    [TestCase("Pin", "Pin")]
    [TestCase("Cancel", "Close")]
    public void Run_FinishingCommand_FinishesWithItsAction(string command, string action)
    {
        Assert.That(_session.Run(Enum.Parse<OverlayCommand>(command)).Action, Is.EqualTo(Enum.Parse<OverlayAction>(action)));
    }

    [Test]
    public void Run_CopyWithoutSelection_DoesNothing()
    {
        _session.Run(OverlayCommand.ClearSelection);

        Assert.That(_session.Run(OverlayCommand.Copy).Action, Is.EqualTo(OverlayAction.None));
    }

    [Test]
    public void CtrlA_NotTyping_SelectsTheMonitorUnderTheCursor()
    {
        var result = _session.KeyDown(OverlayKey.A, shift: false, ctrl: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_session.State.Selection, Is.EqualTo(Monitor));
            Assert.That(_session.State.Mode, Is.EqualTo(OverlayMode.Selected));
            Assert.That(result.Action, Is.EqualTo(OverlayAction.None));
        }
    }

    [Test]
    public void Delete_NotTyping_ClearsTheSelectionKeepingDrawings()
    {
        _session.KeyDown(OverlayKey.R, shift: false, ctrl: false);
        _session.MouseDown(new Point(500, 400));
        _session.MouseUp(new Point(600, 500), shift: false);

        _session.KeyDown(OverlayKey.Delete, shift: false, ctrl: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_session.State.Selection, Is.Null);
            Assert.That(_session.Toolbars, Is.Null);
            Assert.That(_session.Editor.Shapes, Has.Count.EqualTo(1), "drawings stay");
        }
    }

    [Test]
    public void CtrlA_Typing_SelectsTheTextNotTheScreen()
    {
        StartTyping();

        _session.KeyDown(OverlayKey.A, shift: false, ctrl: true);

        Assert.That(_session.State.Selection, Is.EqualTo(Selected));
    }

    [Test]
    public void CtrlZ_ThenCtrlShiftZ_UndoesAndRedoes()
    {
        _session.KeyDown(OverlayKey.L, shift: false, ctrl: false);
        _session.MouseDown(new Point(450, 450));
        _session.MouseUp(new Point(500, 500), shift: false);

        _session.KeyDown(OverlayKey.Z, shift: false, ctrl: true);
        var afterUndo = _session.Editor.Shapes.Count;
        _session.KeyDown(OverlayKey.Z, shift: true, ctrl: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterUndo, Is.Zero);
            Assert.That(_session.Editor.Shapes, Has.Count.EqualTo(1));
        }
    }

    [Test]
    public void Wheel_WithoutTool_Ignored_WithTool_ChangesWidthAndShowsReadout()
    {
        _session.Wheel(2);
        var untouched = _session.Editor.Style.Width;
        _session.KeyDown(OverlayKey.P, shift: false, ctrl: false);

        _session.Wheel(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(untouched, Is.EqualTo(3));
            Assert.That(_session.Editor.Style.Width, Is.EqualTo(5));
            Assert.That(_session.WidthReadout, Is.True);
        }
    }

    [Test]
    public void DoubleClick_WithTool_DoesNotCopy()
    {
        _session.KeyDown(OverlayKey.P, shift: false, ctrl: false);

        Assert.That(_session.DoubleClick(new Point(450, 450)).Action, Is.EqualTo(OverlayAction.None));
    }

    [Test]
    public void SetColor_ChangesStyle()
    {
        _session.SetColor(0x123456);

        Assert.That(_session.Editor.Style.Color, Is.EqualTo(0x123456u));
    }

    [Test]
    public void Typing_EditingKeys_MoveTheCaretAndSelect()
    {
        StartTyping();
        foreach (var c in "abc")
        {
            _session.Char(c);
        }

        _session.KeyDown(OverlayKey.Home, shift: false, ctrl: false);
        _session.KeyDown(OverlayKey.Delete, shift: false, ctrl: false);
        _session.KeyDown(OverlayKey.End, shift: true, ctrl: false);
        var selected = _session.Editor.Highlight;
        _session.KeyDown(OverlayKey.A, shift: false, ctrl: true);
        var all = _session.Editor.Highlight;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(selected?.Width, Is.EqualTo(20), "Shift+End selects \"bc\"");
            Assert.That(all, Is.EqualTo(selected), "Ctrl+A: the same two letters");
            Assert.That(_session.Editor.IsTyping, Is.True);
        }
    }

    [Test]
    public void Typing_DoubleClickOnText_SelectsTheWordInsteadOfCopying()
    {
        StartTyping();
        _session.Char('a');

        var result = _session.DoubleClick(new Point(452, 455));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Action, Is.EqualTo(OverlayAction.None));
            Assert.That(_session.Editor.Highlight, Is.Not.Null);
        }
    }

    [Test]
    public void KeyDown_E_PicksTheEraser()
    {
        _session.KeyDown(OverlayKey.E, shift: false, ctrl: false);

        Assert.That(_session.Editor.Tool, Is.EqualTo(Tool.Eraser));
    }

    [Test]
    public void Toolbars_WhileDrawing_HiddenAndBackAfterwards()
    {
        _session.KeyDown(OverlayKey.R, shift: false, ctrl: false);
        _session.MouseDown(new Point(600, 500));
        _session.MouseMove(new Point(650, 540), shift: false);
        var whileDrawing = _session.Toolbars;

        _session.MouseUp(new Point(650, 540), shift: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(whileDrawing, Is.Null, "nothing over what is being drawn");
            Assert.That(_session.Toolbars, Is.Not.Null);
        }
    }

    [Test]
    public void GroupButton_Click_PicksItsToolAndStartsTheHoldTimer()
    {
        var result = Click(ToolbarButton.Shapes);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_session.Editor.Tool, Is.EqualTo(Tool.Rectangle));
            Assert.That(result.StartHold, Is.True);
            Assert.That(_session.Flyout, Is.Null, "released before the hold: just a click");
        }
    }

    [Test]
    public void GroupButton_Held_OpensTheFlyout()
    {
        var button = _session.Toolbars!.Area(ToolbarButton.Shapes);
        _session.MouseDown(button.Location + new Size(2, 2));

        _session.HoldElapsed();

        Assert.That(_session.Flyout, Is.EqualTo(ToolbarButton.Shapes));
    }

    [Test]
    public void GroupButton_ClickedWhileActive_TurnsTheToolOff()
    {
        Click(ToolbarButton.Lines);

        Click(ToolbarButton.Lines);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_session.Editor.Tool, Is.Null, "back to moving the selection");
            Assert.That(_session.Flyout, Is.Null);
        }
    }

    [Test]
    public void GroupButton_HeldWhileActive_OpensTheFlyoutKeepingTheTool()
    {
        Click(ToolbarButton.Lines);

        OpenFlyout(ToolbarButton.Lines);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_session.Flyout, Is.EqualTo(ToolbarButton.Lines));
            Assert.That(_session.Editor.Tool, Is.EqualTo(Tool.Line));
        }
    }

    [Test]
    public void Flyout_PickingATool_UsesItAndTheGroupRemembersIt()
    {
        OpenFlyout(ToolbarButton.Shapes);
        var flyout = _session.FlyoutArea!.Value;

        _session.MouseDown(new Point(flyout.X + (2 * OverlayMetrics.ForDpi(96).ButtonSize) + 2, flyout.Y + 2));
        _session.KeyDown(OverlayKey.P, shift: false, ctrl: false);
        Click(ToolbarButton.Shapes);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_session.Editor.Tool, Is.EqualTo(Tool.Ellipse));
            Assert.That(_session.Shown(ToolbarButton.Shapes), Is.EqualTo(Tool.Ellipse));
            Assert.That(_session.Flyout, Is.Null);
        }
    }

    [Test]
    public void Flyout_HeldDraggedAndReleasedOnATool_PicksIt()
    {
        var button = _session.Toolbars!.Area(ToolbarButton.Freehand);
        _session.MouseDown(button.Location + new Size(2, 2));
        _session.HoldElapsed();
        var flyout = _session.FlyoutArea!.Value;

        _session.MouseUp(new Point(flyout.Right - 2, flyout.Y + 2), shift: false);

        Assert.That(_session.Editor.Tool, Is.EqualTo(Tool.Marker));
    }

    [Test]
    public void Flyout_ClickElsewhere_ClosesIt()
    {
        OpenFlyout(ToolbarButton.Lines);

        _session.MouseDown(new Point(600, 500));

        Assert.That(_session.Flyout, Is.Null);
    }

    [TestCase("O", "Ellipse")]
    [TestCase("F", "FilledRectangle")]
    public void KeyDown_ShapeLetter_PicksItAndTheGroupShowsIt(string key, string tool)
    {
        _session.KeyDown(Enum.Parse<OverlayKey>(key), shift: false, ctrl: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_session.Editor.Tool.ToString(), Is.EqualTo(tool));
            Assert.That(_session.Shown(ToolbarButton.Shapes).ToString(), Is.EqualTo(tool));
        }
    }

    // Press, the hold timer fires, release on the button itself.
    private void OpenFlyout(ToolbarButton button)
    {
        var point = _session.Toolbars!.Area(button).Location + new Size(2, 2);
        _session.MouseDown(point);
        _session.HoldElapsed();
        _session.MouseUp(point, shift: false);
    }

    private SessionResult Click(ToolbarButton button)
    {
        var point = _session.Toolbars!.Area(button).Location + new Size(2, 2);
        var result = _session.MouseDown(point);
        _session.MouseUp(point, shift: false);
        return result;
    }

    private void StartTyping()
    {
        _session.KeyDown(OverlayKey.T, shift: false, ctrl: false);
        _session.MouseDown(new Point(450, 450));
        _session.MouseUp(new Point(450, 450), shift: false);
    }
}