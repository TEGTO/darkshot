using Darkshot.Capture;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Darkshot.Integration.Tests.Capture;

// Reads the real desktop, so content is whatever is on screen; only sizes and differences are asserted.
[NonParallelizable]
public sealed class ScreenGrabTests
{
    [Test]
    public void Grab_Monitor_IsOpaqueImageOfItsSize()
    {
        var monitor = ScreenGrab.MonitorAt(ScreenGrab.CursorPosition());

        var image = ScreenGrab.Grab(monitor, includeCursor: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((image.Width, image.Height), Is.EqualTo((monitor.Width, monitor.Height)));
            Assert.That(image.Pixels, Is.All.GreaterThanOrEqualTo(0xFF000000u), "alpha forced opaque");
        }
    }

    [Test]
    public void MonitorAt_WorkArea_FitsInsideMonitor()
    {
        var cursor = ScreenGrab.CursorPosition();

        var monitor = ScreenGrab.MonitorAt(cursor);
        var work = ScreenGrab.MonitorAt(cursor, workArea: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(monitor.Contains(work), Is.True);
            Assert.That(CapturedScreen.VirtualScreen().Contains(monitor), Is.True);
        }
    }

    [Test]
    public void Grab_IncludeCursor_DrawsItIntoTheImage()
    {
        // The screen does not change between the two grabs, so any difference is the drawn cursor.
        var cursor = ScreenGrab.CursorPosition();
        var area = new Rectangle(cursor.X - 16, cursor.Y - 16, 64, 64);
        Assume.That(CursorShowing(), Is.True, "no visible cursor on this session (e.g. RDP without a mouse)");

        var without = ScreenGrab.Grab(area, includeCursor: false);
        var with = ScreenGrab.Grab(area, includeCursor: true);
        Assume.That((ScreenGrab.CursorPosition(), CursorShowing()), Is.EqualTo((cursor, true)), "the real mouse moved or the pointer hid meanwhile");

        Assert.That(with.Pixels.Zip(without.Pixels).Count(p => p.First != p.Second), Is.GreaterThan(20), "cursor pixels differ");
    }

    [Test]
    public void Foreground_ReturnsSomeWindowOrNull()
    {
        // Which window is in front depends on the machine; this only proves the Win32 calls work together.
        var window = ScreenGrab.Foreground();

        Assert.That(window is null || window.ClassName.Length > 0, Is.True);
    }

    private static unsafe bool CursorShowing()
    {
        var info = new CURSORINFO { cbSize = (uint)sizeof(CURSORINFO) };
        return PInvoke.GetCursorInfo(&info) && info.flags == CURSORINFO_FLAGS.CURSOR_SHOWING;
    }
}