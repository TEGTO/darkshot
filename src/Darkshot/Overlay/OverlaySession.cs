using System.Drawing;
using Darkshot.Annotations;

namespace Darkshot.Overlay;

// Dirty is the annotation area to repaint; chrome (selection, toolbars, labels) is diffed through OverlayFrame.
internal readonly record struct SessionResult(OverlayAction Action = OverlayAction.None, Rectangle? Dirty = null, bool PickColor = false);

// Decides whether input goes to the toolbars, the annotation editor or the selection. Free of Win32.
internal sealed class OverlaySession(OverlayState state, AnnotationEditor editor, OverlayMetrics metrics, Func<Point, Rectangle> monitorAt)
{
    public OverlayState State { get; } = state;

    public AnnotationEditor Editor { get; } = editor;

    // Shown briefly in the size label after the wheel changes the stroke width.
    public bool WidthReadout { get; private set; }

    // Hidden while the selection is being created, moved or resized, so they never chase the mouse.
    public Toolbars? Toolbars => State is { Mode: OverlayMode.Selected, Selection: { Width: > 0, Height: > 0 } selection }
        ? Toolbars.Place(selection, monitorAt(new Point(selection.Right - 1, selection.Bottom - 1)), metrics.ButtonSize, metrics.Gap)
        : null;

    public ToolbarButton? Hovered => Editor.IsDrawing ? null : Toolbars?.HitTest(State.Cursor);

    // With a tool, a click draws anywhere but on the toolbars, handles and border (which still move and resize the
    // selection); strokes may run outside the selection, and only the part inside it is copied.
    public bool IsDrawingArea(Point point) =>
        Editor.Tool is not null && State.Mode == OverlayMode.Selected && State.HandleAt(point) is SelectionHandle.Inside or SelectionHandle.None
        && Toolbars?.Contains(point) != true;

    public SessionResult MouseDown(Point point)
    {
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
        Editor.IsTyping ? new SessionResult(Dirty: Editor.CancelText()) : new SessionResult(State.Cancel());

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

        if (!ctrl && ToolFor(key) is { } tool && State.Mode == OverlayMode.Selected)
        {
            return Press(Toolbars.ButtonOf(tool));
        }

        return Finish(State.KeyDown(key, shift, ctrl));
    }

    private SessionResult Press(ToolbarButton button)
    {
        if (Toolbars.ToolOf(button) is { } tool)
        {
            var dirty = Editor.CommitText();
            Editor.Tool = Editor.Tool == tool ? null : tool;
            return new SessionResult(Dirty: dirty);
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

    // Text still being typed belongs in the output.
    private SessionResult Finish(OverlayAction action) =>
        new(action, action is OverlayAction.Copy or OverlayAction.Save or OverlayAction.Pin ? Editor.CommitText() : null);

    private static Tool? ToolFor(OverlayKey key) => key switch
    {
        OverlayKey.P => Tool.Pen,
        OverlayKey.L => Tool.Line,
        OverlayKey.A => Tool.Arrow,
        OverlayKey.R => Tool.Rectangle,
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