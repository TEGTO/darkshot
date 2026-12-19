using System.Drawing;

namespace Darkshot.Overlay;

internal enum OverlayMode
{
    Idle,
    Creating,
    Selected,
    Moving,
    Resizing,
}

internal enum OverlayKey
{
    Escape,
    Enter,
    C,
    S,
    Z,
    Y,
    P,
    L,
    A,
    R,
    M,
    T,
    E,
    F,
    O,
    Backspace,
    Left,
    Up,
    Right,
    Down,
    Home,
    End,
    Delete,
}

internal enum OverlayAction
{
    None,
    Close,
    Copy,
    Save,
    Pin,
}

// Mouse/keyboard behaviour of the region overlay, free of Win32 so it can be unit tested.
internal sealed class OverlayState(Rectangle bounds, int handleTolerance)
{
    private const int ShiftNudge = 10;

    private Point _anchor;
    private Rectangle _start;
    private SelectionHandle _handle;

    public Rectangle Bounds { get; } = bounds;

    public Rectangle? Selection { get; private set; }

    public Point Cursor { get; private set; }

    public OverlayMode Mode { get; private set; } = OverlayMode.Idle;

    // The loupe is a precision aid while an edge is being placed; it would only cover the image afterwards.
    public bool ShowLoupe => Mode is OverlayMode.Idle or OverlayMode.Creating or OverlayMode.Resizing;

    public SelectionHandle HandleAt(Point point) =>
        Selection is { } selection ? SelectionGeometry.HitTest(selection, point, handleTolerance) : SelectionHandle.None;

    public void MouseDown(Point point)
    {
        point = SelectionGeometry.Clamp(point, Bounds);
        Cursor = point;
        _anchor = point;
        _handle = HandleAt(point);
        switch (_handle)
        {
            case SelectionHandle.None:
                Mode = OverlayMode.Creating;
                Selection = new Rectangle(point, Size.Empty);
                break;
            case SelectionHandle.Inside or SelectionHandle.Border:
                Mode = OverlayMode.Moving;
                _start = Selection!.Value;
                break;
            default:
                Mode = OverlayMode.Resizing;
                _start = Selection!.Value;
                break;
        }
    }

    public void MouseMove(Point point)
    {
        Cursor = SelectionGeometry.Clamp(point, Bounds);
        Selection = Mode switch
        {
            OverlayMode.Creating => SelectionGeometry.FromDrag(_anchor, Cursor, Bounds),
            OverlayMode.Moving => SelectionGeometry.Move(_start, new Size(point.X - _anchor.X, point.Y - _anchor.Y), Bounds),
            OverlayMode.Resizing => SelectionGeometry.Resize(_start, _handle, Cursor, Bounds),
            _ => Selection,
        };
    }

    public void MouseUp(Point point)
    {
        MouseMove(point);
        if (Mode == OverlayMode.Idle)
        {
            return;
        }

        // A click without a drag clears the selection rather than leaving an invisible 0×0 one.
        if (Selection is not { Width: > 0, Height: > 0 })
        {
            Selection = null;
            Mode = OverlayMode.Idle;
            return;
        }

        Mode = OverlayMode.Selected;
    }

    // Repeat-last-region: start with an existing selection, ready to annotate or copy.
    public void Select(Rectangle selection)
    {
        var visible = Rectangle.Intersect(selection, Bounds);
        if (visible.Width > 0 && visible.Height > 0)
        {
            Selection = visible;
            Mode = OverlayMode.Selected;
        }
    }

    public OverlayAction DoubleClick(Point point) =>
        Selection is { } selection && selection.Contains(point) ? OverlayAction.Copy : OverlayAction.None;

    // Right-click: first clears the selection, then closes.
    public OverlayAction Cancel()
    {
        if (Selection is null)
        {
            return OverlayAction.Close;
        }

        Selection = null;
        Mode = OverlayMode.Idle;
        return OverlayAction.None;
    }

    public OverlayAction KeyDown(OverlayKey key, bool shift, bool ctrl = false)
    {
        // One Esc closes, selection or not, as in Lightshot.
        if (key == OverlayKey.Escape)
        {
            return OverlayAction.Close;
        }

        if (Selection is not { } selection || Mode != OverlayMode.Selected)
        {
            return OverlayAction.None;
        }

        switch (key)
        {
            case OverlayKey.Enter:
            case OverlayKey.C when ctrl:
                return OverlayAction.Copy;
            case OverlayKey.S when ctrl:
                return OverlayAction.Save;
        }

        var step = shift ? ShiftNudge : 1;
        var delta = key switch
        {
            OverlayKey.Left => new Size(-step, 0),
            OverlayKey.Right => new Size(step, 0),
            OverlayKey.Up => new Size(0, -step),
            OverlayKey.Down => new Size(0, step),
            _ => Size.Empty,
        };
        if (delta.IsEmpty)
        {
            return OverlayAction.None;
        }

        Selection = SelectionGeometry.Move(selection, delta, Bounds);
        return OverlayAction.None;
    }
}