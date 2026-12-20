using System.Drawing;

namespace Darkshot.Annotations;

// Where a point falls on the text being typed: in it (caret, selection) or on its frame (drag to move).
internal enum TextHit
{
    None,
    Inside,
    Frame,
}

// The annotations of one overlay: finished shapes, the one being drawn or typed, and undo/redo.
// Every change returns the screen area to repaint, so the window never repaints the whole selection.
internal sealed class AnnotationEditor(AnnotationStyle style, Func<string, int, TextMask> renderText)
{
    private readonly List<Shape> _shapes = [];
    // Whole lists rather than single shapes: reopening text or erasing changes shapes in place, not just at the end.
    private readonly Stack<Shape[]> _undo = new();
    private readonly Stack<Shape[]> _redo = new();
    private StrokeSmoother? _stroke;
    private Point _start;
    private Typing? _typing;
    private TextDrag _textDrag;
    private Point _dragFrom;

    private enum TextDrag
    {
        None,
        Select,
        Move,
    }

    public AnnotationStyle Style { get; } = style;

    public Tool? Tool { get; set; }

    public IReadOnlyList<Shape> Shapes => _shapes;

    // The shape being drawn or typed, painted like a finished one.
    public Shape? Current { get; private set; }

    public bool IsDrawing => _stroke is not null;

    public bool IsTyping => _typing is not null;

    public bool IsDraggingText => _textDrag != TextDrag.None;

    public Rectangle? Caret => _typing is { } t ? new Rectangle(t.Origin.X + X(t.Caret), t.Origin.Y, 1, LineHeight) : null;

    // The selected part of the text being typed.
    public Rectangle? Highlight => _typing is { HasSelection: true } t
        ? Rectangle.FromLTRB(t.Origin.X + X(t.SelectionStart), t.Origin.Y, t.Origin.X + X(t.SelectionEnd), t.Origin.Y + LineHeight)
        : null;

    // The frame around the text being typed; dragging it moves the text.
    public Rectangle? TextBox => _typing is { } t
        ? Rectangle.Inflate(new Rectangle(t.Origin, new Size(Math.Max(Current?.Text?.Width ?? 0, 1) + 1, LineHeight)), Pad, Pad)
        : null;

    public IEnumerable<Shape> All => Current is null ? _shapes : _shapes.Append(Current);

    private int LineHeight => Current?.Text?.Height ?? ShapeGeometry.TextHeight(Style.Width);

    private int Pad => Math.Max(3, LineHeight / 5);

    public TextHit HitText(Point point)
    {
        if (TextBox is not { } box || !box.Contains(point))
        {
            return TextHit.None;
        }

        return Rectangle.Inflate(box, -Pad, -Pad).Contains(point) ? TextHit.Inside : TextHit.Frame;
    }

    // A finished text under the point, topmost first, that a click with the text tool reopens.
    public int? TextAt(Point point)
    {
        for (var i = _shapes.Count - 1; i >= 0; i--)
        {
            if (_shapes[i] is { Tool: Annotations.Tool.Text, Content: not null } shape
                && Rectangle.Inflate(ShapeGeometry.Bounds(shape), Pad, Pad).Contains(point))
            {
                return i;
            }
        }

        return null;
    }

    public Rectangle? Begin(Point point)
    {
        if (_typing is not null && HitText(point) is var hit and not TextHit.None)
        {
            _textDrag = hit == TextHit.Inside ? TextDrag.Select : TextDrag.Move;
            _dragFrom = point;
            return hit == TextHit.Inside ? PlaceCaret(point, extend: false) : null;
        }

        if (Tool is not { } tool)
        {
            return null;
        }

        var dirty = CommitText();
        if (tool == Annotations.Tool.Text)
        {
            if (TextAt(point) is { } index)
            {
                return Union(dirty, Reopen(index, point));
            }

            _typing = new Typing(string.Empty, point);
            return Union(dirty, Retype());
        }

        _start = point;
        _stroke = new StrokeSmoother(point, ShapeGeometry.StrokeWidth(tool, Style.Width));
        Current = NewShape(tool, [point, point]);
        return Union(dirty, ShapeGeometry.Bounds(Current));
    }

    public Rectangle? Drag(Point point, bool shift)
    {
        if (_typing is { } typing)
        {
            return _textDrag switch
            {
                TextDrag.Select => PlaceCaret(point, extend: true),
                TextDrag.Move => MoveText(typing, point),
                _ => null,
            };
        }

        if (_stroke is null || Current is null)
        {
            return null;
        }

        if (Current.Tool is Annotations.Tool.Pen or Annotations.Tool.Marker or Annotations.Tool.Eraser)
        {
            var changed = _stroke.Add(point);
            Current = Current with { Points = _stroke.Points };

            // Only the end of the stroke changed: repainting all of it on every move made long strokes lag.
            return ShapeGeometry.Bounds(Current with { Points = changed });
        }

        var before = ShapeGeometry.Bounds(Current);
        var end = shift ? ShapeGeometry.Constrain(Current.Tool, _start, point) : point;
        Current = Current with { Points = [_start, end] };

        return Rectangle.Union(before, ShapeGeometry.Bounds(Current));
    }

    public Rectangle? End()
    {
        if (_textDrag != TextDrag.None)
        {
            _textDrag = TextDrag.None;
            return null;
        }

        if (_stroke is null || Current is null)
        {
            return null;
        }

        var shape = Current;
        _stroke = null;
        Current = null;
        Add(shape);
        return ShapeGeometry.Bounds(shape);
    }

    public Rectangle? Undo() => IsTyping ? CancelText() : Restore(_undo, _redo);

    public Rectangle? Redo() => IsTyping ? null : Restore(_redo, _undo);

    public Rectangle? ChangeWidth(int steps)
    {
        Style.Width = Math.Clamp(Style.Width + steps, AnnotationStyle.MinWidth, AnnotationStyle.MaxWidth);
        return IsTyping ? Retype() : null;
    }

    public Rectangle? Type(char c)
    {
        if (_typing is not { } t)
        {
            return null;
        }

        var at = t.SelectionStart;
        t.Value = t.Value.Remove(at, t.SelectionEnd - at).Insert(at, c.ToString());
        t.Collapse(at + 1);
        return Retype();
    }

    public Rectangle? Backspace() => DeleteAround(-1);

    public Rectangle? Delete() => DeleteAround(1);

    // Left/Right: with a selection and no Shift the caret jumps to its edge, as in any text box.
    public Rectangle? MoveCaret(int delta, bool extend)
    {
        if (_typing is not { } t)
        {
            return null;
        }

        if (!extend && t.HasSelection)
        {
            return SetCaret(delta < 0 ? t.SelectionStart : t.SelectionEnd, extend: false);
        }

        return SetCaret(Math.Clamp(t.Caret + delta, 0, t.Value.Length), extend);
    }

    public Rectangle? MoveCaretToEdge(bool end, bool extend)
    {
        if (_typing is not { } t)
        {
            return null;
        }

        return SetCaret(end ? t.Value.Length : 0, extend);
    }

    public Rectangle? SelectAll()
    {
        if (_typing is not { } t)
        {
            return null;
        }

        t.Anchor = 0;
        t.Caret = t.Value.Length;
        return TypingArea();
    }

    public Rectangle? SelectWord(Point point)
    {
        if (_typing is not { } t || HitText(point) != TextHit.Inside)
        {
            return null;
        }

        var index = IndexAt(point);
        int start = index, end = index;
        while (start > 0 && !char.IsWhiteSpace(t.Value[start - 1]))
        {
            start--;
        }

        while (end < t.Value.Length && !char.IsWhiteSpace(t.Value[end]))
        {
            end++;
        }

        t.Anchor = start;
        t.Caret = end;
        return TypingArea();
    }

    public Rectangle? CommitText()
    {
        if (_typing is not { } t)
        {
            return null;
        }

        var dirty = TypingArea();
        var edited = t.Value.Length > 0 ? Current : null;
        _typing = null;
        _textDrag = TextDrag.None;
        Current = null;
        if (t.Original is not { } original)
        {
            if (edited is not null)
            {
                Add(edited);
            }

            return dirty;
        }

        if (edited is not null && Same(original, edited))
        {
            _shapes.Insert(t.Index, original); // only looked at: no undo step
            return dirty;
        }

        _undo.Push([.. _shapes[..t.Index], original, .. _shapes[t.Index..]]);
        _redo.Clear();
        if (edited is not null)
        {
            _shapes.Insert(t.Index, edited);
        }

        return Union(dirty, ShapeGeometry.Bounds(original));
    }

    public Rectangle? CancelText()
    {
        if (_typing is not { } t)
        {
            return null;
        }

        var dirty = TypingArea();
        _typing = null;
        _textDrag = TextDrag.None;
        Current = null;
        if (t.Original is { } original)
        {
            _shapes.Insert(t.Index, original);
            dirty = Union(dirty, ShapeGeometry.Bounds(original));
        }

        return dirty;
    }

    // The text comes off the list while it is edited and goes back on commit; it takes on its own colour and size.
    private Rectangle? Reopen(int index, Point click)
    {
        var shape = _shapes[index];
        _shapes.RemoveAt(index);
        Style.Color = shape.Color;
        Style.Width = shape.Width;
        _typing = new Typing(shape.Content!, Point.Truncate(shape.Points[0])) { Original = shape, Index = index };
        Current = shape;
        _textDrag = TextDrag.Select;
        _dragFrom = click;
        return Union(PlaceCaret(click, extend: false), ShapeGeometry.Bounds(shape));
    }

    private Rectangle? PlaceCaret(Point point, bool extend) => SetCaret(IndexAt(point), extend);

    private Rectangle? SetCaret(int index, bool extend)
    {
        var t = _typing!;
        t.Caret = index;
        if (!extend)
        {
            t.Anchor = index;
        }

        return TypingArea();
    }

    private Rectangle? MoveText(Typing typing, Point point)
    {
        var before = TypingArea();
        typing.Origin += new Size(point.X - _dragFrom.X, point.Y - _dragFrom.Y);
        _dragFrom = point;
        Current = Current! with { Points = [typing.Origin] };
        return Union(before, TypingArea());
    }

    private Rectangle? DeleteAround(int direction)
    {
        if (_typing is not { } t)
        {
            return null;
        }

        if (!t.HasSelection)
        {
            var at = t.Caret + Math.Min(direction, 0);
            if (at < 0 || at >= t.Value.Length)
            {
                return null;
            }

            t.Anchor = at;
            t.Caret = at + 1;
        }

        var start = t.SelectionStart;
        t.Value = t.Value.Remove(start, t.SelectionEnd - start);
        t.Collapse(start);
        return Retype();
    }

    // The character boundary nearest the point.
    private int IndexAt(Point point)
    {
        var t = _typing!;
        var x = point.X - t.Origin.X;
        var best = 0;
        for (var i = 1; i <= t.Value.Length; i++)
        {
            if (Math.Abs(X(i) - x) < Math.Abs(X(best) - x))
            {
                best = i;
            }
        }

        return best;
    }

    // Offset of the boundary before character `index` of the text being typed.
    private int X(int index)
    {
        if (index == 0 || Current?.Text is not { } mask)
        {
            return 0;
        }

        return mask.Advances is { Length: > 0 } advances
            ? advances[Math.Min(index, advances.Length) - 1]
            : mask.Width * index / Math.Max(1, _typing!.Value.Length);
    }

    private Rectangle? Retype()
    {
        var before = TypingArea();
        var t = _typing!;
        var mask = renderText(t.Value, ShapeGeometry.TextHeight(Style.Width));
        Current = NewShape(Annotations.Tool.Text, [t.Origin]) with { Text = mask, Content = t.Value };
        return Union(before, TypingArea());
    }

    private Rectangle? TypingArea() => TextBox is { } box ? Rectangle.Inflate(box, 1, 1) : null;

    private Rectangle? Restore(Stack<Shape[]> from, Stack<Shape[]> to)
    {
        if (!from.TryPop(out var restored))
        {
            return null;
        }

        var current = _shapes.ToArray();
        to.Push(current);
        _shapes.Clear();
        _shapes.AddRange(restored);
        Rectangle? dirty = null;
        foreach (var shape in current.Except(restored, ReferenceEqualityComparer.Instance).Concat(restored.Except(current, ReferenceEqualityComparer.Instance)))
        {
            dirty = Union(dirty, ShapeGeometry.Bounds((Shape)shape!));
        }

        return dirty;
    }

    private static bool Same(Shape a, Shape b) =>
        a.Content == b.Content && a.Color == b.Color && a.Width == b.Width && a.Points[0] == b.Points[0];

    private Shape NewShape(Tool tool, PointF[] points) => new(tool, Style.Color, Style.Width, points);

    private void Add(Shape shape)
    {
        _undo.Push([.. _shapes]);
        _redo.Clear();
        _shapes.Add(shape);
    }

    private static Rectangle? Union(Rectangle? a, Rectangle? b) => (a, b) switch
    {
        ({ } x, { } y) => Rectangle.Union(x, y),
        _ => a ?? b,
    };

    private sealed class Typing(string value, Point origin)
    {
        public string Value { get; set; } = value;

        public Point Origin { get; set; } = origin;

        public int Caret { get; set; } = value.Length;

        public int Anchor { get; set; } = value.Length;

        public Shape? Original { get; init; }

        public int Index { get; init; }

        public bool HasSelection => Caret != Anchor;

        public int SelectionStart => Math.Min(Caret, Anchor);

        public int SelectionEnd => Math.Max(Caret, Anchor);

        public void Collapse(int at) => Caret = Anchor = at;
    }
}