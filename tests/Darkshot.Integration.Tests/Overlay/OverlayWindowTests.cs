using System.Drawing;
using Darkshot.Capture;
using Darkshot.Overlay;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Darkshot.Integration.Tests.Overlay;

// Drives a real (never shown) overlay window with real window messages.
[NonParallelizable]
public sealed class OverlayWindowTests
{
    private const ushort VkEscape = 0x1B;
    private const ushort VkReturn = 0x0D;

    private readonly List<(OverlayAction Action, Rectangle? Selection)> _finished = [];
    private OverlayWindow _overlay = null!;

    [SetUp]
    public void SetUp()
    {
        _finished.Clear();
        _overlay = new OverlayWindow(CapturedScreen.Blank(new Rectangle(0, 0, 640, 480)), (a, s) => _finished.Add((a, s)));
    }

    [TearDown]
    public void TearDown() => _overlay.Dispose();

    [Test]
    public void MouseDrag_ThenEnter_AcceptsSelection()
    {
        Send(PInvoke.WM_LBUTTONDOWN, 0, Coords(100, 120));
        Send(PInvoke.WM_MOUSEMOVE, 0, Coords(200, 180));
        Send(PInvoke.WM_LBUTTONUP, 0, Coords(300, 240));
        Send(PInvoke.WM_KEYDOWN, VkReturn, 0);

        Assert.That(_finished, Is.EqualTo(new[] { (OverlayAction.Accept, (Rectangle?)Rectangle.FromLTRB(100, 120, 300, 240)) }));
    }

    [Test]
    public void Escape_Twice_ClearsThenCloses()
    {
        Send(PInvoke.WM_LBUTTONDOWN, 0, Coords(10, 10));
        Send(PInvoke.WM_LBUTTONUP, 0, Coords(50, 50));

        Send(PInvoke.WM_KEYDOWN, VkEscape, 0);
        var afterFirst = _finished.Count;
        Send(PInvoke.WM_KEYDOWN, VkEscape, 0);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterFirst, Is.Zero, "first Esc only clears the selection");
            Assert.That(_finished, Is.EqualTo(new[] { (OverlayAction.Close, (Rectangle?)null) }));
        }
    }

    [Test]
    public void RightClick_WithoutSelection_Closes()
    {
        Send(PInvoke.WM_RBUTTONUP, 0, Coords(10, 10));

        Assert.That(_finished.Single().Action, Is.EqualTo(OverlayAction.Close));
    }

    [Test]
    public void DisplayChange_ClosesOnceEvenIfMoreInputFollows()
    {
        Send(PInvoke.WM_DISPLAYCHANGE, 0, 0);
        Send(PInvoke.WM_KEYDOWN, VkEscape, 0);

        Assert.That(_finished, Has.Count.EqualTo(1));
    }

    [Test]
    public void Paint_WhileHidden_DoesNotThrow()
    {
        Send(PInvoke.WM_PAINT, 0, 0);

        Assert.That(_finished, Is.Empty);
    }

    private static nint Coords(int x, int y) => (y << 16) | x;

    private void Send(uint msg, nuint wParam, nint lParam) => PInvoke.SendMessage(_overlay.Handle, msg, new WPARAM(wParam), new LPARAM(lParam));
}