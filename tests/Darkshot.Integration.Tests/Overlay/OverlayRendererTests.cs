using Darkshot.Annotations;
using Darkshot.Capture;
using Darkshot.Overlay;
using System.Drawing;

namespace Darkshot.Integration.Tests.Overlay;

public sealed class OverlayRendererTests
{
    private const uint Accent = 0x8B5CF6;
    private static readonly Rectangle Bounds = new(0, 0, 400, 300);
    private static readonly Rectangle Selected = Rectangle.FromLTRB(100, 80, 260, 200);

    private CapturedScreen _source = null!;
    private CapturedScreen _target = null!;
    private OverlayRenderer _renderer = null!;
    private OverlayMetrics _metrics = null!;

    [SetUp]
    public void SetUp()
    {
        _source = CapturedScreen.Blank(Bounds);
        var pixels = _source.OriginalPixels();
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = 0xFFC8A064; // #C8A064, a mid tone so dimming is visible
        }

        _source.RefreshDimmed();
        _target = CapturedScreen.Blank(Bounds);
        _metrics = OverlayMetrics.ForDpi(96);
        _renderer = new OverlayRenderer(_source, _metrics, 96);
    }

    [TearDown]
    public void TearDown()
    {
        _renderer.Dispose();
        _source.Dispose();
        _target.Dispose();
    }

    [Test]
    public void Paint_Selected_DimsOutsideKeepsInsideAndFramesIt()
    {
        var state = new OverlayState(Bounds, _metrics.HandleSize);
        state.MouseDown(Selected.Location);
        state.MouseUp(new Point(Selected.Right, Selected.Bottom));

        Render(state);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Rgb(20, 250), Is.EqualTo(0x645032u), "outside the selection must be dimmed to half");
            Assert.That(Rgb(180, 140), Is.EqualTo(0xC8A064u), "inside the selection must be the original pixels");
            Assert.That(Enumerable.Range(180, 10).Any(x => Rgb(x, Selected.Top - 1) == Accent), Is.True, "the selection border must have accent dashes");
            Assert.That(Rgb(Selected.Left - 3, Selected.Top), Is.EqualTo(Accent), "a handle's ring must sit around the corner");
            Assert.That(Rgb(Selected.Left, Selected.Top), Is.EqualTo(0xC8A064u), "the handle is hollow");
        }
    }

    [Test]
    public void Paint_Idle_DrawsLoupeWithAccentFrame()
    {
        var state = new OverlayState(Bounds, _metrics.HandleSize);
        state.MouseMove(new Point(50, 50));

        var frame = Render(state);
        var loupe = frame.Loupe!.Value;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Rgb(loupe.Left, loupe.Top), Is.EqualTo(Accent), "loupe frame");
            Assert.That(Rgb(loupe.Left + 3, loupe.Top + 3), Is.EqualTo(0xC8A064u), "zoomed pixels are undimmed originals");
        }
    }

    [Test]
    public void Paint_HighZoomSmallLoupe_CentresCursorCellWithReadableInfo()
    {
        _renderer.Dispose();
        _metrics = OverlayMetrics.ForDpi(96, loupeZoom: 16, loupeSize: 100);
        _renderer = new OverlayRenderer(_source, _metrics, 96);
        var state = new OverlayState(Bounds, _metrics.HandleSize);
        state.MouseMove(new Point(50, 50));

        var loupe = Render(state).Loupe!.Value;
        var centre = loupe.Left + (_metrics.LoupeCells / 2 * _metrics.LoupeZoom);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(loupe.Width, Is.GreaterThanOrEqualTo(OverlayMetrics.MinLoupeSide), "room for the coordinates");
            Assert.That(Rgb(centre, loupe.Top + (_metrics.LoupeCells / 2 * _metrics.LoupeZoom)), Is.EqualTo(Accent), "cursor cell is framed in the middle");
            Assert.That(Rgb(centre + 8, loupe.Top + 4), Is.EqualTo(0xC8A064u), "16x16 blocks of the original pixel");
        }
    }

    [Test]
    public void Paint_Annotation_DrawnOverTheDimToo()
    {
        var state = Selected_();
        var editor = NewEditor();
        editor.Tool = Tool.Line;
        // Runs from inside the selection to well outside it.
        editor.Begin(new Point(150, 140));
        editor.Drag(new Point(380, 140), shift: false);
        editor.End();

        Render(state, editor);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Rgb(200, 140), Is.EqualTo(0xFF3B30u), "on the line inside the selection");
            Assert.That(Rgb(330, 140), Is.EqualTo(0xFF3B30u), "stays visible over the dim, as in Lightshot");
        }
    }

    [Test]
    public void Paint_Selected_DrawsToolbarsWithIcons()
    {
        var state = Selected_();
        var editor = NewEditor();
        editor.Tool = Tool.Arrow;

        var frame = Render(state, editor);
        var bars = frame.Toolbars!;
        var arrow = bars.Area(ToolbarButton.Lines);
        var close = bars.Area(ToolbarButton.Close);
        var colors = new HashSet<uint>();
        for (var y = close.Top; y < close.Bottom; y++)
        {
            for (var x = close.Left; x < close.Right; x++)
            {
                colors.Add(Rgb(x, y));
            }
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Rgb(close.Left + 1, close.Top + 1), Is.EqualTo(0x1E1E24u), "toolbar panel");
            Assert.That(Rgb(arrow.Left + 1, arrow.Top + 1), Is.EqualTo(0x3B3A50u), "active tool background");
            Assert.That(colors, Does.Contain(0xE6E6EBu), "close glyph drawn in the icon colour");
            Assert.That(colors, Has.Count.GreaterThan(3), "glyph edges are anti-aliased");
        }
    }

    // Every tool plus a hovered toolbar button; with DARKSHOT_TEST_IMAGES set this is the frame to eyeball.
    [Test]
    public void Paint_FullScene_DrawsEveryToolAndTooltip()
    {
        var state = Selected_();
        using var text = new TextMaskRenderer();
        var editor = new AnnotationEditor(new AnnotationStyle(), text.Render);
        void Stroke(Tool tool, params Point[] points)
        {
            editor.Tool = tool;
            editor.Begin(points[0]);
            foreach (var point in points.Skip(1))
            {
                editor.Drag(point, shift: false);
            }

            editor.End();
        }

        Stroke(Tool.Rectangle, new Point(110, 90), new Point(170, 130));
        Stroke(Tool.Arrow, new Point(120, 190), new Point(200, 140));
        Stroke(Tool.Pen, new Point(190, 95), new Point(200, 110), new Point(215, 100), new Point(230, 120), new Point(250, 105));
        editor.Style.Color = 0xFFCC00;
        Stroke(Tool.Marker, new Point(180, 175), new Point(250, 175));
        editor.Style.Color = 0xFFFFFF;
        editor.Tool = Tool.Text;
        editor.Begin(new Point(205, 150));
        foreach (var c in "Hi!")
        {
            editor.Type(c);
        }

        editor.CommitText();
        editor.Tool = Tool.Arrow;
        var bars = Toolbars.Place(Selected, Bounds, _metrics.ButtonSize, _metrics.Gap);
        var hovered = bars.Area(ToolbarButton.Save);
        state.MouseMove(new Point(hovered.X + 5, hovered.Y + 5));

        var frame = Render(state, editor);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(frame.TooltipText, Is.EqualTo("Save (Ctrl+S)"));
            Assert.That(Rgb(140, 90), Is.EqualTo(0xFF3B30u), "rectangle top edge");
            Assert.That(Rgb(hovered.Left + 1, hovered.Top + 1), Is.EqualTo(0x2E3036u), "hovered button background");
        }
    }

    private OverlayState Selected_()
    {
        var state = new OverlayState(Bounds, _metrics.HandleSize);
        state.MouseDown(Selected.Location);
        state.MouseUp(new Point(Selected.Right, Selected.Bottom));
        return state;
    }

    private static AnnotationEditor NewEditor() => new(new AnnotationStyle(), (_, h) => new TextMask(0, h, []));

    private uint Rgb(int x, int y) => _target.PixelAt(new Point(x, y)) & 0xFFFFFF;

    private OverlayFrame Render(OverlayState state, AnnotationEditor? editor = null)
    {
        var session = new OverlaySession(state, editor ?? NewEditor(), _metrics, _ => Bounds);
        var frame = OverlayFrame.Build(session, _metrics, _renderer.MeasureLabel, _ => Bounds);
        _renderer.Paint(_target.OriginalDc, _target.OriginalPixels(), Bounds.Width, Bounds, session, frame);
        Windows.Win32.PInvoke.GdiFlush();
        TestImages.SaveIfRequested(_target, TestContext.CurrentContext.Test.Name);
        return frame;
    }
}