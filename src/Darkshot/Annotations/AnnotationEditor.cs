using System.Drawing;

namespace Darkshot.Annotations;

// The annotations of one overlay: finished shapes, the one being drawn or typed, and undo/redo.
// Every change returns the screen area to repaint, so the window never repaints the whole selection.
internal sealed class AnnotationEditor(AnnotationStyle style, Func<string, int, TextMask> renderText)
{
    private readonly List<Shape> _shapes = [];
    private readonly Stack<Shape> _redo = new();
    private List<PointF>? _stroke;
    private Point _start;
    private string? _typed;
    private Point _textOrigin;

    public AnnotationStyle Style { get; } = style;

    public Tool? Tool { get; set; }

    public IReadOnlyList<Shape> Shapes => _shapes;

    // The shape being drawn or typed, painted like a finished one.
    public Shape? Current { get; private set; }

    public bool IsDrawing => _stroke is not null;

    public bool IsTyping => _typed is not null;

    public Rectangle? Caret => IsTyping
        ? new Rectangle(_textOrigin.X + (Current?.Text?.Width ?? 0), _textOrigin.Y, 1, Current?.Text?.Height ?? ShapeGeometry.TextHeight(Style.Width))
        : null;

    public IEnumerable<Shape> All => Current is null ? _shapes : _shapes.Append(Current);

    public Rectangle? Begin(Point point)
    {
        if (Tool is not { } tool)
        {
            return null;
        }

        var dirty = CommitText();
        if (tool == Annotations.Tool.Text)
        {
            _typed = string.Empty;
            _textOrigin = point;
            return Union(dirty, Retype());
        }

        _start = point;
        _stroke = [point];
        Current = NewShape(tool, [point, point]);
        return Union(dirty, ShapeGeometry.Bounds(Current));
    }

    public Rectangle? Drag(Point point, bool shift)
    {
        if (_stroke is null || Current is null)
        {
            return null;
        }

        var before = ShapeGeometry.Bounds(Current);
        if (Current.Tool is Annotations.Tool.Pen or Annotations.Tool.Marker)
        {
            _stroke.Add(point);
            Current = Current with { Points = _stroke.ToArray() };
        }
        else
        {
            var end = shift ? ShapeGeometry.Constrain(Current.Tool, _start, point) : point;
            Current = Current with { Points = [_start, end] };
        }

        return Rectangle.Union(before, ShapeGeometry.Bounds(Current));
    }

    public Rectangle? End()
    {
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

    public Rectangle? Undo()
    {
        if (IsTyping)
        {
            return CancelText();
        }

        if (_shapes.Count == 0)
        {
            return null;
        }

        var shape = _shapes[^1];
        _shapes.RemoveAt(_shapes.Count - 1);
        _redo.Push(shape);
        return ShapeGeometry.Bounds(shape);
    }

    public Rectangle? Redo()
    {
        if (IsTyping || !_redo.TryPop(out var shape))
        {
            return null;
        }

        _shapes.Add(shape);
        return ShapeGeometry.Bounds(shape);
    }

    public Rectangle? ChangeWidth(int steps)
    {
        Style.Width = Math.Clamp(Style.Width + steps, AnnotationStyle.MinWidth, AnnotationStyle.MaxWidth);
        return IsTyping ? Retype() : null;
    }

    public Rectangle? Type(char c)
    {
        if (_typed is null)
        {
            return null;
        }

        _typed += c;
        return Retype();
    }

    public Rectangle? Backspace()
    {
        if (string.IsNullOrEmpty(_typed))
        {
            return null;
        }

        _typed = _typed[..^1];
        return Retype();
    }

    public Rectangle? CommitText()
    {
        if (_typed is null)
        {
            return null;
        }

        var dirty = TypingArea();
        if (_typed.Length > 0 && Current is not null)
        {
            Add(Current);
        }

        _typed = null;
        Current = null;
        return dirty;
    }

    public Rectangle? CancelText()
    {
        if (_typed is null)
        {
            return null;
        }

        var dirty = TypingArea();
        _typed = null;
        Current = null;
        return dirty;
    }

    private Rectangle? Retype()
    {
        var before = TypingArea();
        var mask = renderText(_typed!, ShapeGeometry.TextHeight(Style.Width));
        Current = NewShape(Annotations.Tool.Text, [_textOrigin]) with { Text = mask };
        return Union(before, TypingArea());
    }

    // Text plus its caret; the caret sits just past the text's right edge.
    private Rectangle? TypingArea()
    {
        if (Caret is not { } caret)
        {
            return null;
        }

        var text = Current is null ? caret : ShapeGeometry.Bounds(Current);
        return Rectangle.Union(text, Rectangle.Inflate(caret, 1, 1));
    }

    private Shape NewShape(Tool tool, PointF[] points) => new(tool, Style.Color, Style.Width, points);

    private void Add(Shape shape)
    {
        _shapes.Add(shape);
        _redo.Clear();
    }

    private static Rectangle? Union(Rectangle? a, Rectangle? b) => (a, b) switch
    {
        ({ } x, { } y) => Rectangle.Union(x, y),
        _ => a ?? b,
    };
}