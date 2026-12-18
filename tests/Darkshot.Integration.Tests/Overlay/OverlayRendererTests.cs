using System.Drawing;
using Darkshot.Capture;
using Darkshot.Overlay;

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
            Assert.That(Rgb(180, Selected.Top - 1), Is.EqualTo(Accent), "the selection border must be the accent colour");
            Assert.That(Rgb(Selected.Left, Selected.Top), Is.EqualTo(Accent), "a handle must sit on the corner");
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

    private uint Rgb(int x, int y) => _target.PixelAt(new Point(x, y)) & 0xFFFFFF;

    private OverlayFrame Render(OverlayState state)
    {
        var frame = OverlayFrame.Build(state, _metrics, _renderer.MeasureLabel, _ => Bounds);
        _renderer.Paint(_target.OriginalDc, Bounds, state, frame);
        Windows.Win32.PInvoke.GdiFlush();
        TestImages.SaveIfRequested(_target, TestContext.CurrentContext.Test.Name);
        return frame;
    }
}