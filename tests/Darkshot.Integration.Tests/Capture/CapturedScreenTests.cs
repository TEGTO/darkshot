using Darkshot.Capture;

namespace Darkshot.Integration.Tests.Capture;

public sealed class CapturedScreenTests
{
    [Test]
    public void Capture_VirtualScreen_MatchesItsSizeAndHasContent()
    {
        var bounds = CapturedScreen.VirtualScreen();

        using var capture = CapturedScreen.Capture(bounds);

        var pixels = capture.OriginalPixels();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(capture.ScreenBounds, Is.EqualTo(bounds));
            Assert.That(pixels.Length, Is.EqualTo(bounds.Width * bounds.Height));
            Assert.That(pixels.ToArray().Distinct().Take(2).Count(), Is.EqualTo(2), "a real desktop has more than one colour");
        }
    }

    [Test]
    public void RefreshDimmed_AfterEditingPixels_UpdatesDimmedCopy()
    {
        using var capture = CapturedScreen.Blank(new System.Drawing.Rectangle(0, 0, 4, 2));
        capture.OriginalPixels().Fill(0xFFFFFFFF);

        capture.RefreshDimmed();

        using var probe = CapturedScreen.Blank(new System.Drawing.Rectangle(0, 0, 4, 2));
        Windows.Win32.PInvoke.BitBlt(probe.OriginalDc, 0, 0, 4, 2, capture.DimmedDc, 0, 0, Windows.Win32.Graphics.Gdi.ROP_CODE.SRCCOPY);
        Windows.Win32.PInvoke.GdiFlush();
        Assert.That(probe.OriginalPixels().ToArray(), Is.All.EqualTo(0x7F7F7F7Fu));
    }

    [Test]
    public void Paste_ImageAtScreenSpot_LandsThereClippedToTheScreen()
    {
        // A virtual screen that starts left of the primary monitor, as with a monitor on the left.
        using var capture = CapturedScreen.Blank(new System.Drawing.Rectangle(-10, 0, 20, 10));
        var image = new Darkshot.Output.RasterImage(4, 2, Enumerable.Repeat(0xFFFFFFFFu, 8).ToArray());

        capture.Paste(image, new System.Drawing.Point(-8, 3));
        capture.Paste(image, new System.Drawing.Point(8, 0)); // half off the right edge

        using (Assert.EnterMultipleScope())
        {
            Assert.That(capture.PixelAt(new System.Drawing.Point(2, 3)), Is.EqualTo(0xFFFFFFFFu));
            Assert.That(capture.PixelAt(new System.Drawing.Point(1, 3)), Is.Zero);
            Assert.That(capture.PixelAt(new System.Drawing.Point(19, 1)), Is.EqualTo(0xFFFFFFFFu));
        }
    }
}