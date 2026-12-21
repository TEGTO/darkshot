using Darkshot.Annotations;
using Darkshot.Overlay;
using System.Drawing;

namespace Darkshot.Tests.Overlay;

public sealed class OverlayFrameTests
{
    private static readonly OverlayMetrics Metrics = OverlayMetrics.ForDpi(96);
    private static readonly Rectangle Monitor = new(0, 0, 1000, 800);

    private static OverlayFrame Build(OverlayState state) =>
        OverlayFrame.Build(Session(state), Metrics, _ => new Size(60, 20), _ => Monitor);

    private static OverlaySession SelectedSession()
    {
        var session = Session(new OverlayState(Monitor, 4));
        session.MouseDown(new Point(100, 100));
        session.MouseUp(new Point(420, 340), shift: false);
        return session;
    }

    private static OverlaySession Session(OverlayState state) =>
        new(state, new AnnotationEditor(new AnnotationStyle(), (_, h) => new TextMask(0, h, [])), Metrics, _ => Monitor);

    [Test]
    public void Build_NoSelection_OnlyLoupe()
    {
        var state = new OverlayState(Monitor, 4);
        state.MouseMove(new Point(300, 300));

        var frame = Build(state);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(frame.Selection, Is.Null);
            Assert.That(frame.Label, Is.Null);
            Assert.That(frame.Loupe, Is.Not.Null);
            Assert.That(frame.Areas().Count(), Is.EqualTo(1));
        }
    }

    [Test]
    public void Build_Selected_HasSizeLabelAndNoLoupe()
    {
        var state = new OverlayState(Monitor, 4);
        state.MouseDown(new Point(100, 100));
        state.MouseUp(new Point(420, 340));

        var frame = Build(state);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(frame.LabelText, Is.EqualTo("320 × 240"));
            Assert.That(frame.Loupe, Is.Null);
            Assert.That(frame.SelectionChrome!.Value.Contains(frame.Selection!.Value), Is.True);
        }
    }

    // The stroke plus 3 px on each side for the ring around it.
    [TestCase("P", 1, 7)]
    [TestCase("P", 3, 9)]
    [TestCase("P", 20, 26)]
    [TestCase("M", 3, 18)] // the marker paints 4× wider
    public void Build_StrokeToolInDrawingArea_ShowsBrushOfStrokeSize(string key, int width, int side)
    {
        var session = SelectedSession();
        session.Editor.Style.Width = width;
        session.KeyDown(Enum.Parse<OverlayKey>(key), shift: false, ctrl: false);
        session.MouseMove(new Point(250, 200), shift: false);

        var brush = OverlayFrame.Build(session, Metrics, _ => new Size(60, 20), _ => Monitor).Brush;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(brush?.Size, Is.EqualTo(new Size(side, side)));
            Assert.That(brush!.Value.Contains(250, 200), Is.True, "centred on the cursor");
        }
    }

    [TestCase("T")]
    [TestCase("F")]
    [TestCase(null)]
    public void Build_ToolWithoutStrokeOrNoTool_NoBrush(string? key)
    {
        var session = SelectedSession();
        if (key is not null)
        {
            session.KeyDown(Enum.Parse<OverlayKey>(key), shift: false, ctrl: false);
        }

        session.MouseMove(new Point(250, 200), shift: false);

        Assert.That(OverlayFrame.Build(session, Metrics, _ => new Size(60, 20), _ => Monitor).Brush, Is.Null);
    }

    [Test]
    public void Build_GroupButtonHeldOpen_NoTooltipOverItsFlyout()
    {
        var session = SelectedSession();
        var button = session.Toolbars!.Area(ToolbarButton.Freehand);
        session.MouseDown(button.Location + new Size(2, 2));
        session.HoldElapsed();
        session.MouseUp(button.Location + new Size(2, 2), shift: false);

        var frame = OverlayFrame.Build(session, Metrics, _ => new Size(60, 20), _ => Monitor);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(frame.FlyoutArea, Is.Not.Null, "the flyout is open");
            Assert.That(frame.Tooltip, Is.Null);
        }
    }

    [Test]
    public void DirtyRects_OnlyBrushMoved_RepaintsJustTheBrush()
    {
        var session = SelectedSession();
        session.KeyDown(OverlayKey.P, shift: false, ctrl: false);
        session.MouseMove(new Point(250, 200), shift: false);
        var before = OverlayFrame.Build(session, Metrics, _ => new Size(60, 20), _ => Monitor);
        session.MouseMove(new Point(260, 210), shift: false);
        var after = OverlayFrame.Build(session, Metrics, _ => new Size(60, 20), _ => Monitor);

        Assert.That(OverlayFrame.DirtyRects(before, after), Is.EqualTo([before.Brush!.Value, after.Brush!.Value]));
    }

    [Test]
    public void DirtyRects_SelectionMoved_RepaintsStripsNotTheMiddle()
    {
        var state = new OverlayState(Monitor, 4);
        state.MouseDown(new Point(100, 100));
        state.MouseUp(new Point(500, 400));
        state.MouseDown(new Point(300, 250));
        var before = Build(state);
        state.MouseMove(new Point(305, 250));
        var after = Build(state);

        var dirty = OverlayFrame.DirtyRects(before, after).ToArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(dirty.Any(r => r.Contains(300, 250)), Is.False, "the unchanged middle");
            Assert.That(dirty.Any(r => r.Contains(102, 250)), Is.True, "uncovered left strip");
            Assert.That(dirty.Any(r => r.Contains(503, 250)), Is.True, "newly covered right strip");
            Assert.That(dirty.Sum(r => r.Width * r.Height), Is.LessThan(400 * 300 / 3), "far less than the selection");
        }
    }

    [Test]
    public void DirtyRects_SameFrame_IsEmpty()
    {
        var state = new OverlayState(Monitor, 4);

        Assert.That(OverlayFrame.DirtyRects(Build(state), Build(state)), Is.Empty);
    }

    [Test]
    public void DirtyRects_LoupeMoved_RepaintsOldAndNewPosition()
    {
        var state = new OverlayState(Monitor, 4);
        state.MouseMove(new Point(100, 100));
        var before = Build(state);
        state.MouseMove(new Point(400, 400));
        var after = Build(state);

        Assert.That(OverlayFrame.DirtyRects(before, after), Is.EqualTo([before.Loupe!.Value, after.Loupe!.Value]));
    }
}