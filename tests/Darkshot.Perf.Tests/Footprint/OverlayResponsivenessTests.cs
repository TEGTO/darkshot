using Darkshot.Capture;
using Darkshot.Overlay;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Darkshot.Perf.Tests.Footprint;

// Each mouse move is sent synchronously, and the overlay paints before returning (UpdateWindow), so the time per
// message is input plus repaint. Medians keep one-off scheduler hiccups out; the growth check catches work that
// scales with the stroke (repainting all of it on every move), whatever the machine's speed.
[Category("Footprint")]
[NonParallelizable]
public sealed partial class OverlayResponsivenessTests
{
    private const int Moves = 600;
    private const nint PerMonitorAwareV2 = -4;
    private const double MaxStrokeMoveMs = 2;      // was 4–9 ms before strokes repainted only their new segment
    private const double MaxSelectionMoveMs = 6.5; // ~4–5 ms now, ~8 ms before the border painted only the dashes in view
    private const double MaxGrowth = 2;            // the end of a long stroke against its start
    private const double GrowthSlackMs = 0.5;      // so sub-millisecond noise can't fail the ratio

    private CapturedScreen _capture = null!;
    private OverlayWindow _overlay = null!;
    private Rectangle _monitor;

    [OneTimeSetUp]
    public void ShowOverlay()
    {
        SetProcessDpiAwarenessContext(PerMonitorAwareV2);
        _monitor = ScreenGrab.MonitorAt(new Point(10, 10));
        _capture = CapturedScreen.Blank(_monitor);
        _capture.OriginalPixels().Fill(0xFFE8E8F0);
        _capture.RefreshDimmed();
        _overlay = new OverlayWindow(_capture, (_, _) => { }, showLoupe: false, paceToDisplay: false); // the paint work, not the wait for the display
        _overlay.Show();
        Drag(new Point(100, 100), new Point(_monitor.Width - 200, _monitor.Height - 200));
    }

    [OneTimeTearDown]
    public void CloseOverlay()
    {
        _overlay.Dispose();
        _capture.Dispose();
    }

    [Order(1)]
    [TestCase('P')]
    [TestCase('M')]
    [TestCase('E')]
    public void Stroke_LongAndFast_StaysCheapToTheEnd(char toolKey)
    {
        Key(toolKey);
        var times = Stroke();
        Key(toolKey); // back to moving the selection

        var (median, first, last) = (Median(times), Median(times[..(Moves / 4)]), Median(times[^(Moves / 4)..]));
        TestContext.Out.WriteLine($"{toolKey}: median {median:F2} ms, first quarter {first:F2}, last quarter {last:F2}");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(median, Is.LessThanOrEqualTo(MaxStrokeMoveMs), "a stroke move must repaint only a little");
            Assert.That(last, Is.LessThanOrEqualTo((first * MaxGrowth) + GrowthSlackMs), "a move must not cost more as the stroke grows");
        }
    }

    // After the strokes above, so the drawings under the moving selection are repainted too.
    [Test]
    [Order(2)]
    public void Selection_DraggedOverDrawings_StaysCheap()
    {
        var times = new double[300];
        Send(PInvoke.WM_LBUTTONDOWN, 1, new Point(400, 400));
        for (var i = 0; i < times.Length; i++)
        {
            times[i] = Timed(PInvoke.WM_MOUSEMOVE, 1, new Point(400 + ((i % 60) * 3), 400 + ((i % 40) * 2)));
        }

        Send(PInvoke.WM_LBUTTONUP, 0, new Point(400, 400));

        TestContext.Out.WriteLine($"selection move: median {Median(times):F2} ms");
        Assert.That(Median(times), Is.LessThanOrEqualTo(MaxSelectionMoveMs));
    }

    private double[] Stroke()
    {
        var times = new double[Moves];
        int width = _monitor.Width - 600, height = _monitor.Height - 600;
        Send(PInvoke.WM_LBUTTONDOWN, 1, new Point(200, 200));
        for (var i = 0; i < Moves; i++)
        {
            var t = i / (double)Moves;
            times[i] = Timed(PInvoke.WM_MOUSEMOVE, 1, new Point(200 + (int)(width * t), 200 + (int)(height * (0.5 + (0.5 * Math.Sin(t * 40))))));
        }

        Send(PInvoke.WM_LBUTTONUP, 0, new Point(300, 300));
        return times;
    }

    private void Drag(Point from, Point to)
    {
        Send(PInvoke.WM_LBUTTONDOWN, 1, from);
        Send(PInvoke.WM_MOUSEMOVE, 1, to);
        Send(PInvoke.WM_LBUTTONUP, 0, to);
    }

    private double Timed(uint message, nuint keys, Point client)
    {
        var clock = Stopwatch.StartNew();
        Send(message, keys, client);
        return clock.Elapsed.TotalMilliseconds;
    }

    private void Send(uint message, nuint keys, Point client) =>
        PInvoke.SendMessage(_overlay.Handle, message, new WPARAM(keys), new LPARAM((client.Y << 16) | client.X));

    private void Key(char key) => PInvoke.SendMessage(_overlay.Handle, PInvoke.WM_KEYDOWN, new WPARAM(key), new LPARAM(0));

    private static double Median(double[] times)
    {
        var sorted = times.Order().ToArray();
        return sorted[sorted.Length / 2];
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetProcessDpiAwarenessContext(nint context);
}