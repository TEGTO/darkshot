using Darkshot.Annotations;
using System.Drawing;

namespace Darkshot.Overlay;

// Dirty is the annotation area to repaint; chrome (selection, toolbars, labels) is diffed through OverlayFrame.
// StartHold asks the window for the press-and-hold timer that opens a group's flyout (HoldElapsed).
internal readonly record struct SessionResult(OverlayAction Action = OverlayAction.None, Rectangle? Dirty = null, bool PickColor = false, bool StartHold = false, bool ShowMenu = false);

// The right-click menu. Values are menu item ids, so none is 0 (TrackPopupMenu's "nothing chosen").
internal enum OverlayCommand
{
    Copy = 1,
    Save,
    Pin,
    SelectFullscreen,
    ClearSelection,
    Cancel,
}

// Decides whether input goes to the toolbars, the annotation editor or the selection. Free of Win32.
internal sealed class OverlaySession(OverlayState state, AnnotationEditor editor, OverlayMetrics metrics, Func<Point, Rectangle> monitorAt)
{
    // The tool each group button stands for: the last one picked from it.
    private readonly Dictionary<ToolbarButton, Tool> _chosen = [];
    private ToolbarButton? _holding;
    private bool _releaseTurnsOff; // pressed while its tool was active: a click (not a hold) turns the tool off

    public OverlayState State { get; } = state;

    // The group whose flyout is open.
    public ToolbarButton? Flyout { get; private set; }

    public Rectangle? FlyoutArea => Flyout is { } group && Toolbars is { } bars && State.Selection is { } selection
        ? bars.FlyoutFor(group, selection, monitorAt(bars.Area(group).Location), metrics.Gap)
        : null;

    public Tool? FlyoutHovered => FlyoutAt(State.Cursor);

    // The active tool if the group holds it, else the last one picked from it, else its first.
    public Tool Shown(ToolbarButton button)
    {
        var tools = Toolbars.ToolsOf(button);
        if (Editor.Tool is { } active && tools.Contains(active))
        {
            return active;
        }

        return _chosen.TryGetValue(button, out var tool) ? tool : tools[0];
    }

    public AnnotationEditor Editor { get; } = editor;

    // Shown briefly in the size label after the wheel changes the stroke width.
    public bool WidthReadout { get; private set; }

    // Hidden while the selection is being created, moved or resized, and while drawing or dragging text, as in Lightshot:
    // they never chase the mouse or sit over what is being drawn.
    public Toolbars? Toolbars => State is { Mode: OverlayMode.Selected, Selection: { Width: > 0, Height: > 0 } selection }
        && !Editor.IsDrawing && !Editor.IsDraggingText
        ? Toolbars.Place(selection, monitorAt(new Point(selection.Right - 1, selection.Bottom - 1)), metrics.ButtonSize, metrics.Gap)
        : null;

    public ToolbarButton? Hovered => Editor.IsDrawing ? null : Toolbars?.HitTest(State.Cursor);

    // With a tool, a click draws anywhere but on the toolbars, handles and border (which still move and resize the
    // selection); strokes may run outside the selection, and only the part inside it is copied.
    public bool IsDrawingArea(Point point) =>
        Editor.Tool is not null && State.Mode == OverlayMode.Selected && State.HandleAt(point) is SelectionHandle.Inside or SelectionHandle.None
        && Toolbars?.Contains(point) != true && FlyoutArea?.Contains(point) != true;

    public bool OnChrome(Point point) => Toolbars?.Contains(point) == true || FlyoutArea?.Contains(point) == true;

    public SessionResult MouseDown(Point point)
    {
        if (Flyout is not null)
        {
            if (FlyoutAt(point) is { } picked)
            {
                return Pick(picked);
            }

            Flyout = null; // a click anywhere else just closes it, then does what it would have done
        }

        if (Toolbars?.HitTest(point) is { } button)
        {
            return Press(button);
        }

        // The text being typed takes clicks on itself and its frame even where they would hit the selection's border.
        if (IsDrawingArea(point) || Editor.HitText(point) != TextHit.None)
        {
            return new SessionResult(Dirty: Editor.Begin(point));
        }

        // Clicking anywhere else finishes the text being typed.
        var dirty = Editor.CommitText();
        State.MouseDown(point);
        return new SessionResult(Dirty: dirty);
    }

    public SessionResult MouseMove(Point point, bool shift)
    {
        State.MouseMove(point);
        return new SessionResult(Dirty: Editor.IsDrawing || Editor.IsDraggingText ? Editor.Drag(point, shift) : null);
    }

    public SessionResult MouseUp(Point point, bool shift)
    {
        _holding = null; // released before the hold timer: it was a plain click
        if (_releaseTurnsOff)
        {
            _releaseTurnsOff = false;
            return new SessionResult(Dirty: Deselect());
        }

        if (Flyout is not null && FlyoutAt(point) is { } picked)
        {
            return Pick(picked); // held open, dragged onto a tool, released: Photoshop's gesture
        }

        if (Editor.IsDrawing || Editor.IsDraggingText)
        {
            var dragged = Editor.Drag(point, shift);
            return new SessionResult(Dirty: Union(dragged, Editor.End()));
        }

        State.MouseUp(point);
        return default;
    }

    public SessionResult DoubleClick(Point point)
    {
        if (Editor.IsTyping)
        {
            return new SessionResult(Dirty: Editor.SelectWord(point));
        }

        return Editor.Tool is null ? Finish(State.DoubleClick(point)) : default;
    }

    public SessionResult RightClick() =>
        Editor.IsTyping ? new SessionResult(Dirty: Editor.CancelText()) : new SessionResult(ShowMenu: true);

    public bool CanRun(OverlayCommand command) =>
        command is OverlayCommand.SelectFullscreen or OverlayCommand.Cancel || State is { Mode: OverlayMode.Selected, Selection: not null };

    public SessionResult Run(OverlayCommand command)
    {
        if (!CanRun(command))
        {
            return default;
        }

        Flyout = null;
        switch (command)
        {
            case OverlayCommand.SelectFullscreen:
                State.Select(monitorAt(State.Cursor));
                return default;
            case OverlayCommand.ClearSelection:
                State.ClearSelection();
                return default;
            default:
                return Finish(command switch
                {
                    OverlayCommand.Copy => OverlayAction.Copy,
                    OverlayCommand.Save => OverlayAction.Save,
                    OverlayCommand.Pin => OverlayAction.Pin,
                    _ => OverlayAction.Close,
                });
        }
    }

    public SessionResult Wheel(int steps)
    {
        if (Editor.Tool is null)
        {
            return default;
        }

        WidthReadout = true;
        return new SessionResult(Dirty: Editor.ChangeWidth(steps));
    }

    public void HideWidthReadout() => WidthReadout = false;

    public SessionResult SetColor(uint color)
    {
        Editor.Style.Color = color;
        return new SessionResult(Dirty: Editor.ChangeWidth(0)); // re-renders text being typed in the new color
    }

    public SessionResult Char(char c) =>
        Editor.IsTyping && !char.IsControl(c) ? new SessionResult(Dirty: Editor.Type(c)) : default;

    public SessionResult KeyDown(OverlayKey key, bool shift, bool ctrl)
    {
        if (Editor.IsTyping)
        {
            return key switch
            {
                OverlayKey.Escape => new SessionResult(OverlayAction.Close),
                OverlayKey.Enter => new SessionResult(Dirty: Editor.CommitText()),
                OverlayKey.Backspace => new SessionResult(Dirty: Editor.Backspace()),
                OverlayKey.Delete => new SessionResult(Dirty: Editor.Delete()),
                OverlayKey.Left => new SessionResult(Dirty: Editor.MoveCaret(-1, shift)),
                OverlayKey.Right => new SessionResult(Dirty: Editor.MoveCaret(1, shift)),
                OverlayKey.Home => new SessionResult(Dirty: Editor.MoveCaretToEdge(end: false, shift)),
                OverlayKey.End => new SessionResult(Dirty: Editor.MoveCaretToEdge(end: true, shift)),
                OverlayKey.A when ctrl => new SessionResult(Dirty: Editor.SelectAll()),
                OverlayKey.C or OverlayKey.S when ctrl => Finish(State.KeyDown(key, shift, ctrl)),
                _ => default, // letters arrive as WM_CHAR
            };
        }

        if (ctrl && key is OverlayKey.Z or OverlayKey.Y)
        {
            return new SessionResult(Dirty: key == OverlayKey.Z && !shift ? Editor.Undo() : Editor.Redo());
        }

        if (key == OverlayKey.A && ctrl || key == OverlayKey.Delete && !ctrl)
        {
            return Run(key == OverlayKey.A ? OverlayCommand.SelectFullscreen : OverlayCommand.ClearSelection);
        }

        if (!ctrl && ToolFor(key) is { } tool && State.Mode == OverlayMode.Selected)
        {
            // A key pressed again goes back to moving the selection.
            return Editor.Tool == tool ? new SessionResult(Dirty: Deselect()) : Pick(tool);
        }

        return Finish(State.KeyDown(key, shift, ctrl));
    }

    public SessionResult HoldElapsed()
    {
        Flyout = _holding ?? Flyout;
        _holding = null;
        _releaseTurnsOff = false;
        return default;
    }

    // A tool button toggles its tool; a group picks the tool it stands for and opens its flyout when held.
    private SessionResult Press(ToolbarButton button)
    {
        if (Toolbars.ToolsOf(button) is { Length: > 0 } tools)
        {
            if (tools.Length == 1)
            {
                return Editor.Tool == tools[0] ? new SessionResult(Dirty: Deselect()) : Pick(tools[0]);
            }

            // Like any tool button, a click on the active one turns it off; holding it still opens the flyout.
            if (Editor.Tool is { } active && tools.Contains(active))
            {
                _holding = button;
                _releaseTurnsOff = true;
                return new SessionResult(StartHold: true);
            }

            var result = Pick(Shown(button));
            _holding = button;
            return result with { StartHold = true };
        }

        return button switch
        {
            ToolbarButton.Color => new SessionResult(PickColor: true),
            ToolbarButton.Undo => new SessionResult(Dirty: Editor.Undo()),
            ToolbarButton.Pin => Finish(OverlayAction.Pin),
            ToolbarButton.Copy => Finish(OverlayAction.Copy),
            ToolbarButton.Save => Finish(OverlayAction.Save),
            _ => Finish(OverlayAction.Close),
        };
    }

    private SessionResult Pick(Tool tool)
    {
        var dirty = Editor.CommitText();
        _chosen[Toolbars.ButtonOf(tool)] = tool;
        Editor.Tool = tool;
        Flyout = null;
        return new SessionResult(Dirty: dirty);
    }

    private Rectangle? Deselect()
    {
        Editor.Tool = null;
        Flyout = null;
        return Editor.CommitText();
    }

    private Tool? FlyoutAt(Point point) =>
        Flyout is { } group && FlyoutArea is { } area ? Toolbars.FlyoutHit(group, area, point, metrics.ButtonSize) : null;

    // Text still being typed belongs in the output.
    private SessionResult Finish(OverlayAction action) =>
        new(action, action is OverlayAction.Copy or OverlayAction.Save or OverlayAction.Pin ? Editor.CommitText() : null);

    private static Tool? ToolFor(OverlayKey key) => key switch
    {
        OverlayKey.P => Tool.Pen,
        OverlayKey.L => Tool.Line,
        OverlayKey.A => Tool.Arrow,
        OverlayKey.R => Tool.Rectangle,
        OverlayKey.F => Tool.FilledRectangle,
        OverlayKey.O => Tool.Ellipse,
        OverlayKey.M => Tool.Marker,
        OverlayKey.T => Tool.Text,
        OverlayKey.E => Tool.Eraser,
        _ => null,
    };

    private static Rectangle? Union(Rectangle? a, Rectangle? b) => (a, b) switch
    {
        ({ } x, { } y) => Rectangle.Union(x, y),
        _ => a ?? b,
    };
}