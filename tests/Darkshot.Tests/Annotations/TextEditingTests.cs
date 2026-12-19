using Darkshot.Annotations;
using System.Drawing;

namespace Darkshot.Tests.Annotations;

// Caret, selection, moving and reopening text. The fake renderer is 10 px per character, so caret x = 10 × index.
public sealed class TextEditingTests
{
    private static readonly Point Origin = new(100, 100);

    private AnnotationEditor _editor = null!;

    [SetUp]
    public void SetUp()
    {
        _editor = new AnnotationEditor(new AnnotationStyle(), (text, height) => new TextMask(text.Length * 10, height, new byte[text.Length * 10 * height]))
        {
            Tool = Tool.Text
        };
    }

    [Test]
    public void Type_AfterMovingTheCaret_InsertsThere()
    {
        Start("abc");

        _editor.MoveCaret(-1, extend: false);
        _editor.Type('X');

        Assert.That(Committed().Content, Is.EqualTo("abXc"));
    }

    [Test]
    public void Type_OverAShiftSelection_ReplacesIt()
    {
        Start("abc");
        _editor.MoveCaret(-1, extend: true);
        _editor.MoveCaret(-1, extend: true);
        var highlight = _editor.Highlight;

        _editor.Type('Z');

        using (Assert.EnterMultipleScope())
        {
            Assert.That(highlight, Is.EqualTo(new Rectangle(Origin.X + 10, Origin.Y, 20, highlight!.Value.Height)));
            Assert.That(Committed().Content, Is.EqualTo("aZ"));
        }
    }

    [Test]
    public void MoveCaret_WithSelectionNoShift_JumpsToItsEdge()
    {
        Start("abcd");
        _editor.SelectAll();

        _editor.MoveCaret(-1, extend: false);
        _editor.Type('_');

        Assert.That(Committed().Content, Is.EqualTo("_abcd"));
    }

    [Test]
    public void BackspaceAndDelete_RemoveEitherSideOfTheCaret()
    {
        Start("abcd");
        _editor.MoveCaretToEdge(end: false, extend: false);
        _editor.MoveCaret(2, extend: false);

        _editor.Backspace();
        _editor.Delete();

        Assert.That(Committed().Content, Is.EqualTo("ad"));
    }

    [Test]
    public void Delete_AtTheEnd_DoesNothing()
    {
        Start("ab");

        Assert.That(_editor.Delete(), Is.Null);
    }

    [Test]
    public void SelectAllThenBackspace_EmptiesAndCommitsNothing()
    {
        Start("abc");

        _editor.SelectAll();
        _editor.Backspace();
        _editor.CommitText();

        Assert.That(_editor.Shapes, Is.Empty);
    }

    [Test]
    public void Click_InsideText_PlacesTheCaret()
    {
        Start("abcd");

        _editor.Begin(new Point(Origin.X + 21, Origin.Y + 5));
        _editor.End();
        _editor.Type('X');

        Assert.That(Committed().Content, Is.EqualTo("abXcd"));
    }

    [Test]
    public void Drag_InsideText_SelectsTheRange()
    {
        Start("abcd");

        _editor.Begin(new Point(Origin.X + 9, Origin.Y + 5));
        _editor.Drag(new Point(Origin.X + 31, Origin.Y + 5), shift: false);
        _editor.End();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_editor.Highlight?.Left, Is.EqualTo(Origin.X + 10));
            Assert.That(_editor.Highlight?.Width, Is.EqualTo(20));
        }
    }

    [Test]
    public void Drag_OnTheFrame_MovesTheText()
    {
        Start("ab");
        var box = _editor.TextBox!.Value;
        var frame = new Point(box.Left + 1, box.Top + (box.Height / 2));

        var hit = _editor.HitText(frame);
        _editor.Begin(frame);
        _editor.Drag(frame + new Size(30, 20), shift: false);
        _editor.End();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(hit, Is.EqualTo(TextHit.Frame));
            Assert.That(Committed().Points[0], Is.EqualTo(new PointF(130, 120)));
        }
    }

    [Test]
    public void SelectWord_DoubleClickOnAWord_SelectsJustIt()
    {
        Start("ab cd");

        _editor.SelectWord(new Point(Origin.X + 41, Origin.Y + 5));

        Assert.That(_editor.Highlight, Is.EqualTo(new Rectangle(Origin.X + 30, Origin.Y, 20, _editor.Highlight!.Value.Height)));
    }

    [Test]
    public void Click_OnCommittedText_ReopensItAndUndoRestoresTheOriginal()
    {
        Start("abc");
        _editor.CommitText();

        _editor.Begin(new Point(Origin.X + 18, Origin.Y + 5));
        _editor.End();
        var reopened = _editor.IsTyping && _editor.Shapes.Count == 0;
        _editor.Type('Z');
        _editor.CommitText();
        var edited = _editor.Shapes.Single().Content;
        _editor.Undo();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reopened, Is.True, "off the list while it is edited");
            Assert.That(edited, Is.EqualTo("abZc"));
            Assert.That(_editor.Shapes.Single().Content, Is.EqualTo("abc"));
        }
    }

    [Test]
    public void Reopen_UnchangedCommit_AddsNoUndoStep()
    {
        Start("abc");
        _editor.CommitText();

        _editor.Begin(new Point(Origin.X + 5, Origin.Y + 5));
        _editor.End();
        _editor.CommitText();
        _editor.Undo();

        Assert.That(_editor.Shapes, Is.Empty, "the one undo step left is adding the text");
    }

    [Test]
    public void Reopen_TakesOnTheTextsColourAndSize()
    {
        _editor.Style.Color = 0x112233;
        _editor.Style.Width = 7;
        Start("abc");
        _editor.CommitText();
        _editor.Style.Color = 0xFFFFFF;
        _editor.Style.Width = 2;

        _editor.Begin(new Point(Origin.X + 5, Origin.Y + 5));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_editor.Style.Color, Is.EqualTo(0x112233u));
            Assert.That(_editor.Style.Width, Is.EqualTo(7));
        }
    }

    [Test]
    public void CancelText_WhileReopened_PutsTheOriginalBack()
    {
        Start("abc");
        _editor.CommitText();
        _editor.Begin(new Point(Origin.X + 5, Origin.Y + 5));
        _editor.Backspace();

        _editor.CancelText();

        Assert.That(_editor.Shapes.Single().Content, Is.EqualTo("abc"));
    }

    private void Start(string text)
    {
        _editor.Begin(Origin);
        foreach (var c in text)
        {
            _editor.Type(c);
        }
    }

    private Shape Committed()
    {
        _editor.CommitText();
        return _editor.Shapes.Single();
    }
}