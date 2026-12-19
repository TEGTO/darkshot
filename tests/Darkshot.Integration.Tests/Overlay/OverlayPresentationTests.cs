using System.Drawing;
using Darkshot.Capture;
using Darkshot.Overlay;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Darkshot.Integration.Tests.Overlay;

// Checks what reaches the monitor, not what the overlay drew: painting the window's own surface once let the
// compositor present frames missing part of the latest update, and a fast-growing rectangle's far sides blinked off
// although every screenshot (which waits for the compositor) looked right.
[NonParallelizable]
public sealed class OverlayPresentationTests
{
    private const int Moves = 120;
    private const int MinCheckedFrames = 20;
    private static readonly Point Start = new(200, 150);

    [Test]
    public void GrowingRectangle_EveryPresentedFrameHasAllFourSides()
    {
        var monitor = ScreenGrab.MonitorAt(new Point(10, 10));
        using var frames = PresentedFrames.TryOpen(monitor.Width, monitor.Height);
        Assume.That(frames, Is.Not.Null, "Desktop Duplication is unavailable here");
        using var capture = CapturedScreen.Blank(monitor);
        capture.OriginalPixels().Fill(0xFFF4F4F8);
        capture.RefreshDimmed();
        using var overlay = new OverlayWindow(capture, (_, _) => { }, showLoupe: false);
        overlay.Show();
        Send(overlay, PInvoke.WM_LBUTTONDOWN, 1, new Point(50, 50));
        Send(overlay, PInvoke.WM_MOUSEMOVE, 1, new Point(monitor.Width - 100, monitor.Height - 100));
        Send(overlay, PInvoke.WM_LBUTTONUP, 0, new Point(monitor.Width - 100, monitor.Height - 100));
        PInvoke.SendMessage(overlay.Handle, PInvoke.WM_KEYDOWN, new WPARAM('R'), new LPARAM(0));

        var drawing = true;
        var checkedFrames = 0;
        var broken = new List<string>();
        var reader = new Thread(() =>
        {
            while (Volatile.Read(ref drawing))
            {
                if (frames!.Next(50) is var (pixels, pitch) && Corner(pixels, pitch, monitor.Size) is { } corner)
                {
                    checkedFrames++;
                    if (MissingSide(pixels, pitch, corner) is { } side)
                    {
                        broken.Add($"corner {corner}: {side} side missing");
                    }
                }
            }
        });
        reader.Start();

        // Big steps, like a fast real drag: each move grows the rectangle well past its last outline.
        Send(overlay, PInvoke.WM_LBUTTONDOWN, 1, Start);
        for (var i = 1; i <= Moves; i++)
        {
            Send(overlay, PInvoke.WM_MOUSEMOVE, 1, new Point(Start.X + 100 + (i * 10), Start.Y + 100 + (i * 5)));
        }

        Volatile.Write(ref drawing, false);
        reader.Join();
        Send(overlay, PInvoke.WM_LBUTTONUP, 0, new Point(Start.X + 100 + (Moves * 10), Start.Y + 100 + (Moves * 5)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(checkedFrames, Is.GreaterThanOrEqualTo(MinCheckedFrames), "frames presented while drawing");
            Assert.That(broken, Is.Empty, "every presented frame must show the whole rectangle");
        }
    }

    // Where the top and left sides end: the corner the right and bottom sides must meet. Null before it is drawn.
    private static Point? Corner(uint[] pixels, int pitch, Size screen)
    {
        var right = Enumerable.Range(Start.X, screen.Width - Start.X).LastOrDefault(x => IsRed(pixels[(Start.Y * pitch) + x]));
        var bottom = Enumerable.Range(Start.Y, screen.Height - Start.Y).LastOrDefault(y => IsRed(pixels[(y * pitch) + Start.X]));
        return right > Start.X + 60 && bottom > Start.Y + 60 ? new Point(right, bottom) : null;
    }

    // Probed halfway along each, within a few pixels of where the top and left sides say they are.
    private static string? MissingSide(uint[] pixels, int pitch, Point corner)
    {
        bool RedNear(int x, int y, bool alongX) =>
            Enumerable.Range(-6, 7).Any(d => IsRed(pixels[((alongX ? y : y + d) * pitch) + (alongX ? x + d : x)]));

        if (!RedNear(corner.X, (Start.Y + corner.Y) / 2, alongX: true))
        {
            return "right";
        }

        return RedNear((Start.X + corner.X) / 2, corner.Y, alongX: false) ? null : "bottom";
    }

    private static bool IsRed(uint pixel) => ((pixel >> 16) & 0xFF) > 200 && ((pixel >> 8) & 0xFF) < 120 && (pixel & 0xFF) < 120;

    private static void Send(OverlayWindow overlay, uint message, nuint keys, Point client) =>
        PInvoke.SendMessage(overlay.Handle, message, new WPARAM(keys), new LPARAM((client.Y << 16) | client.X));
}