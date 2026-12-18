using System.Drawing;
using Darkshot.Annotations;
using Darkshot.Overlay;

namespace Darkshot.Tests.Overlay;

public sealed class OverlayFrameTests
{
    private static readonly OverlayMetrics Metrics = OverlayMetrics.ForDpi(96);
    private static readonly Rectangle Monitor = new(0, 0, 1000, 800);

    private static OverlayFrame Build(OverlayState state) =>
        OverlayFrame.Build(Session(state), Metrics, _ => new Size(60, 20), _ => Monitor);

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

        Assert.That(OverlayFrame.DirtyRects(before, after), Is.EqualTo(new[] { before.Loupe!.Value, after.Loupe!.Value }));
    }
}