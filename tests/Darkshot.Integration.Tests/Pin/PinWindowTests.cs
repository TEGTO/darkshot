using System.Drawing;
using Darkshot.Capture;
using Darkshot.Output;
using Darkshot.Pin;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Darkshot.Integration.Tests.Pin;

// Real pin windows: one test shows it on screen for a moment to read back its pixels.
[NonParallelizable]
public sealed class PinWindowTests
{
    private const nint HitClient = 1;
    private const nint HitCaption = 2;
    private const uint Teal = 0x00C7BE;
    private static readonly Point Where = new(200, 150);

    private readonly List<PinWindow> _closed = [];
    private readonly List<PinAction> _actions = [];
    private PinWindow _pin = null!;

    [SetUp]
    public void SetUp()
    {
        _closed.Clear();
        _actions.Clear();
        var image = new RasterImage(120, 80, Enumerable.Repeat(0xFF000000 | Teal, 120 * 80).ToArray());
        _pin = new PinWindow(image, Where, (pin, action) =>
        {
            _actions.Add(action);
            if (action == PinAction.Close)
            {
                _closed.Add(pin);
            }
        });
    }

    [TearDown]
    public void TearDown() => _pin.Dispose();

    [Test]
    public void Create_WindowWrapsImageAtItsScreenPosition()
    {
        PInvoke.GetWindowRect(_pin.Handle, out var rect);

        Assert.That(Rectangle.FromLTRB(rect.left, rect.top, rect.right, rect.bottom), Is.EqualTo(new Rectangle(199, 149, 122, 82)));
    }

    [Test]
    public void HitTest_NotHovered_EverythingIsCaption()
    {
        var close = _pin.Layout.Close;

        Assert.That(HitTest(close.X + 3, close.Y + 3), Is.EqualTo(HitCaption));
    }

    [Test]
    public void HitTest_Hovered_CloseButtonIsClient()
    {
        Send(PInvoke.WM_NCMOUSEMOVE, 0, 0);
        var close = _pin.Layout.Close;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_pin.Hovered, Is.True);
            Assert.That(HitTest(close.X + 3, close.Y + 3), Is.EqualTo(HitClient));
            Assert.That(HitTest(10, 40), Is.EqualTo(HitCaption), "the rest still drags");
        }
    }

    [Test]
    public void CloseButtonClick_WhenHovered_Closes()
    {
        Send(PInvoke.WM_NCMOUSEMOVE, 0, 0);
        var close = _pin.Layout.Close;

        Send(PInvoke.WM_LBUTTONUP, 0, Coords(close.X + 3, close.Y + 3));

        Assert.That(_closed, Is.EqualTo(new[] { _pin }));
    }

    [Test]
    public void CopyButtonClick_ReportsCopyAndKeepsThePin()
    {
        Send(PInvoke.WM_NCMOUSEMOVE, 0, 0);
        var copy = _pin.Layout.Buttons().Single(b => b.Action == PinAction.Copy).Area;

        Send(PInvoke.WM_LBUTTONUP, 0, Coords(copy.X + 3, copy.Y + 3));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_actions, Is.EqualTo(new[] { PinAction.Copy }));
            Assert.That(_closed, Is.Empty);
        }
    }

    [Test]
    public void MouseMove_OverAButton_PointsAtItUntilTheMouseMovesOff()
    {
        Send(PInvoke.WM_NCMOUSEMOVE, 0, 0);
        var save = _pin.Layout.Buttons().Single(b => b.Action == PinAction.Save).Area;

        Send(PInvoke.WM_MOUSEMOVE, 0, Coords(save.X + 3, save.Y + 3));
        var pointed = _pin.Pointed;
        Send(PInvoke.WM_NCMOUSEMOVE, 0, 0);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pointed, Is.EqualTo(PinAction.Save));
            Assert.That(_pin.Pointed, Is.Null, "back over the image");
        }
    }

    [Test]
    public void Snapshot_IsTheImageAtWhereItSits()
    {
        var image = _pin.Snapshot();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((image.Width, image.Height), Is.EqualTo((120, 80)));
            Assert.That(image.Pixels, Is.All.EqualTo(0xFF000000 | Teal));
            Assert.That(_pin.ImageOnScreen, Is.EqualTo(Where));
        }
    }

    [TestCase(0x0100u, 0x1Bu)] // WM_KEYDOWN Esc
    [TestCase(0x00A3u, 0u)]    // WM_NCLBUTTONDBLCLK
    public void EscOrDoubleClick_ClosesOnce(uint msg, uint wParam)
    {
        Send(msg, wParam, 0);
        Send(msg, wParam, 0);

        Assert.That(_closed, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Show_PaintsImageWithAccentBorder()
    {
        _pin.Show();
        Send(PInvoke.WM_NCMOUSEMOVE, 0, 0); // hovered: the × shows
        PInvoke.UpdateWindow(_pin.Handle);
        await Task.Delay(200); // let DWM compose the new window before reading the screen

        var shot = ScreenGrab.Grab(new Rectangle(199, 149, 122, 82), includeCursor: false);
        uint At(int x, int y) => shot.Pixels[(y * shot.Width) + x] & 0xFFFFFF;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(At(0, 40), Is.EqualTo(0x8B5CF6u), "border");
            Assert.That(At(30, 40), Is.EqualTo(Teal), "image at 1:1");
            var close = _pin.Layout.Close;
            Assert.That(At(close.Left + 1, close.Top + 1), Is.EqualTo(0x1E1E24u), "× button panel on hover");
        }
    }

    private static nint Coords(int x, int y) => (y << 16) | x;

    private nint HitTest(int clientX, int clientY)
    {
        PInvoke.GetWindowRect(_pin.Handle, out var rect);
        return Send(PInvoke.WM_NCHITTEST, 0, Coords(rect.left + clientX, rect.top + clientY));
    }

    private nint Send(uint msg, nuint wParam, nint lParam) => PInvoke.SendMessage(_pin.Handle, msg, new WPARAM(wParam), new LPARAM(lParam)).Value;
}