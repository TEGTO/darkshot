using Darkshot.Annotations;
using System.Drawing;

namespace Darkshot.Tests.Annotations;

public sealed class AnnotationEditorTests
{
    private AnnotationEditor _editor = null!;

    [SetUp]
    public void SetUp() =>
        // Fake text renderer: 10 px per character, line height = requested height.
        _editor = new AnnotationEditor(new AnnotationStyle(), (text, height) => new TextMask(text.Length * 10, height, new byte[text.Length * 10 * height]));

    [Test]
    public void Begin_NoTool_DoesNothing()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_editor.Begin(new Point(10, 10)), Is.Null);
            Assert.That(_editor.IsDrawing, Is.False);
        }
    }

    [Test]
    public void PenStroke_AddsOneShapeFromPressToRelease()
    {
        _editor.Tool = Tool.Pen;

        _editor.Begin(new Point(10, 10));
        _editor.Drag(new Point(20, 15), shift: false);
        _editor.Drag(new Point(30, 10), shift: false);
        _editor.End();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_editor.Shapes, Has.Count.EqualTo(1));
            Assert.That(_editor.Shapes[0].Points[0], Is.EqualTo(new PointF(10, 10)));
            Assert.That(_editor.Shapes[0].Points[^1], Is.EqualTo(new PointF(30, 10)));
            Assert.That(_editor.Current, Is.Null);
        }
    }

    [Test]
    public void LineDrag_KeepsOnlyEndpointsAndUsesStyle()
    {
        _editor.Tool = Tool.Line;
        _editor.Style.Color = 0x00FF00;

        _editor.Begin(new Point(10, 10));
        _editor.Drag(new Point(50, 50), shift: false);
        _editor.Drag(new Point(60, 12), shift: true);
        _editor.End();

        var shape = _editor.Shapes[0];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(shape.Points, Is.EqualTo([new PointF(10, 10), new PointF(60, 10)]), "Shift snapped it horizontal");
            Assert.That(shape.Color, Is.EqualTo(0x00FF00u));
            Assert.That(shape.Width, Is.EqualTo(3));
        }
    }

    [Test]
    public void Drag_ReturnsAreaCoveringOldAndNewShape()
    {
        _editor.Tool = Tool.Line;
        _editor.Begin(new Point(10, 10));
        _editor.Drag(new Point(100, 10), shift: false);

        var dirty = _editor.Drag(new Point(10, 100), shift: false);

        Assert.That(dirty!.Value.Contains(new Rectangle(10, 10, 90, 90)), Is.True);
    }

    [TestCase("Pen")]
    [TestCase("Marker")]
    [TestCase("Eraser")]
    public void Drag_Freehand_ReturnsOnlyTheEndOfTheStroke(string tool)
    {
        _editor.Tool = Enum.Parse<Tool>(tool);
        _editor.Begin(new Point(10, 10));
        for (var x = 30; x <= 400; x += 10)
        {
            _editor.Drag(new Point(x, 10), shift: false);
        }

        var dirty = _editor.Drag(new Point(400, 30), shift: false)!.Value;

        Assert.That(dirty.Left, Is.GreaterThan(360), "a long stroke must not repaint all of itself on every move");
    }

    [Test]
    public void UndoRedo_RestoresShapesAndNewShapeClearsRedo()
    {
        _editor.Tool = Tool.Rectangle;
        DrawLine(new Point(1, 1), new Point(20, 20));
        DrawLine(new Point(30, 30), new Point(50, 50));

        _editor.Undo();
        var afterUndo = _editor.Shapes.Count;
        _editor.Redo();
        var afterRedo = _editor.Shapes.Count;
        _editor.Undo();
        DrawLine(new Point(60, 60), new Point(70, 70));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterUndo, Is.EqualTo(1));
            Assert.That(afterRedo, Is.EqualTo(2));
            Assert.That(_editor.Redo(), Is.Null, "a new shape clears the redo stack");
            Assert.That(_editor.Shapes, Has.Count.EqualTo(2));
        }
    }

    [Test]
    public void Undo_Empty_ReturnsNull()
    {
        Assert.That(_editor.Undo(), Is.Null);
    }

    [Test]
    public void Typing_CommitAddsTextShape()
    {
        _editor.Tool = Tool.Text;
        _editor.Begin(new Point(40, 40));

        _editor.Type('h');
        _editor.Type('i');
        _editor.Type('!');
        _editor.Backspace();
        var caret = _editor.Caret;
        _editor.CommitText();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(caret!.Value.X, Is.EqualTo(60), "caret sits after two 10 px characters");
            Assert.That(_editor.Shapes, Has.Count.EqualTo(1));
            Assert.That(_editor.Shapes[0].Text!.Width, Is.EqualTo(20));
            Assert.That(_editor.IsTyping, Is.False);
        }
    }

    [Test]
    public void Typing_NothingTyped_CommitAddsNothing()
    {
        _editor.Tool = Tool.Text;
        _editor.Begin(new Point(40, 40));

        var dirty = _editor.CommitText();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_editor.Shapes, Is.Empty);
            Assert.That(dirty, Is.Not.Null, "the caret still has to be erased");
        }
    }

    [Test]
    public void Typing_ClickElsewhere_CommitsAndStartsNewText()
    {
        _editor.Tool = Tool.Text;
        _editor.Begin(new Point(40, 40));
        _editor.Type('a');

        _editor.Begin(new Point(100, 100));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_editor.Shapes, Has.Count.EqualTo(1));
            Assert.That(_editor.IsTyping, Is.True);
            Assert.That(_editor.Caret!.Value.Location, Is.EqualTo(new Point(100, 100)));
        }
    }

    [Test]
    public void Undo_WhileTyping_CancelsTheText()
    {
        _editor.Tool = Tool.Text;
        _editor.Begin(new Point(40, 40));
        _editor.Type('a');

        _editor.Undo();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_editor.IsTyping, Is.False);
            Assert.That(_editor.Shapes, Is.Empty);
        }
    }

    [TestCase(50, 20)]
    [TestCase(-50, 1)]
    public void ChangeWidth_ClampsToRange(int steps, int expected)
    {
        _editor.ChangeWidth(steps);

        Assert.That(_editor.Style.Width, Is.EqualTo(expected));
    }

    [Test]
    public void ChangeWidth_WhileTyping_RerendersTextAtNewSize()
    {
        _editor.Tool = Tool.Text;
        _editor.Begin(new Point(40, 40));
        _editor.Type('a');

        _editor.ChangeWidth(2);

        Assert.That(_editor.Current!.Text!.Height, Is.EqualTo(ShapeGeometry.TextHeight(5)));
    }

    private void DrawLine(Point from, Point to)
    {
        _editor.Begin(from);
        _editor.Drag(to, shift: false);
        _editor.End();
    }
}