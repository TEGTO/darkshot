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
}