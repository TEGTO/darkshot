using System.Drawing;
using Darkshot.Overlay;

namespace Darkshot.Tests.Overlay;

public sealed class OverlayLayoutTests
{
    private static readonly Rectangle Monitor = new(0, 0, 1920, 1080);
    private static readonly Size Loupe = new(120, 158);

    [Test]
    public void SizeLabel_RoomAbove_SitsAboveTopLeft()
    {
        var label = OverlayLayout.SizeLabel(new Rectangle(100, 100, 300, 200), new Size(60, 20), Monitor, gap: 6);

        Assert.That(label, Is.EqualTo(new Rectangle(100, 74, 60, 20)));
    }

    [Test]
    public void SizeLabel_NoRoomAbove_MovesInside()
    {
        var label = OverlayLayout.SizeLabel(new Rectangle(100, 5, 300, 200), new Size(60, 20), Monitor, gap: 6);

        Assert.That(label.Location, Is.EqualTo(new Point(100, 11)));
    }

    [Test]
    public void SizeLabel_AtRightEdge_StaysOnScreen()
    {
        var label = OverlayLayout.SizeLabel(new Rectangle(1900, 500, 20, 20), new Size(60, 20), Monitor, gap: 6);

        Assert.That(label.Right, Is.EqualTo(Monitor.Right));
    }

    [Test]
    public void Loupe_RoomAvailable_SitsBottomRightOfCursor()
    {
        var loupe = OverlayLayout.Loupe(new Point(500, 400), Monitor, Loupe, gap: 18);

        Assert.That(loupe, Is.EqualTo(new Rectangle(518, 418, 120, 158)));
    }

    [Test]
    public void Loupe_NearBottomRightCorner_FlipsBothWays()
    {
        var loupe = OverlayLayout.Loupe(new Point(1900, 1070), Monitor, Loupe, gap: 18);

        Assert.That(loupe, Is.EqualTo(new Rectangle(1900 - 18 - 120, 1070 - 18 - 158, 120, 158)));
    }

    [Test]
    public void Loupe_OnSecondMonitor_StaysInsideIt()
    {
        var second = new Rectangle(1920, 0, 1280, 1024);

        var loupe = OverlayLayout.Loupe(new Point(1925, 1020), second, Loupe, gap: 18);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second.Contains(loupe), Is.True, $"loupe {loupe} must stay on the cursor's monitor");
            Assert.That(loupe.Left, Is.GreaterThan(1925), "flipping right would cross onto the first monitor");
        }
    }

    [Test]
    public void BorderDashes_Selection_RingOutsideWithSolidCorners()
    {
        var metrics = OverlayMetrics.ForDpi(96);
        var selection = new Rectangle(100, 100, 47, 30);
        var outer = Rectangle.Inflate(selection, metrics.Border, metrics.Border);

        var dashes = OverlayLayout.BorderDashes(selection, metrics).ToList();
        bool Covered(int x, int y) => dashes.Exists(d => d.Contains(x, y));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(dashes.TrueForAll(d => outer.Contains(d) && !d.IntersectsWith(selection)), Is.True, "only the ring outside the selection");
            Assert.That(Covered(outer.Left, outer.Top) && Covered(outer.Right - 1, outer.Top) && Covered(outer.Left, outer.Bottom - 1) && Covered(outer.Right - 1, outer.Bottom - 1), Is.True, "corners");
            Assert.That(Covered(outer.Left + metrics.Dash, outer.Top), Is.False, "a gap after the first dash");
            Assert.That(SelectionChromeHoldsBorder(selection, metrics, outer), Is.True, "repaint area covers the border");
        }
    }

    [Test]
    public void Metrics_HighDpi_ScaleBorder()
    {
        Assert.That(OverlayMetrics.ForDpi(192).Border, Is.EqualTo(4));
    }

    [Test]
    public void SelectionChrome_CoversHandles()
    {
        var metrics = OverlayMetrics.ForDpi(96);

        var chrome = OverlayLayout.SelectionChrome(new Rectangle(100, 100, 50, 50), metrics);

        Assert.That(chrome.Contains(new Rectangle(100 - (metrics.HandleSize / 2), 100 - (metrics.HandleSize / 2), 50 + metrics.HandleSize, 50 + metrics.HandleSize)), Is.True);
    }

    [Test]
    public void Metrics_HighDpi_RaisesLoupeFloor()
    {
        Assert.That(OverlayMetrics.ForDpi(144, 16, 100).LoupeSide, Is.GreaterThanOrEqualTo(150));
    }

    [Test]
    public void Metrics_HighDpi_ScaleUiButNotZoom()
    {
        var normal = OverlayMetrics.ForDpi(96);
        var scaled = OverlayMetrics.ForDpi(192);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(scaled.HandleSize, Is.EqualTo(normal.HandleSize * 2));
            Assert.That(scaled.LoupeZoom, Is.EqualTo(normal.LoupeZoom), "zoom is per source pixel, not per DPI");
            Assert.That(scaled.LoupeSize.Height, Is.EqualTo(scaled.LoupeSide + scaled.LoupeInfoHeight));
        }
    }

    [TestCase(8, 120, 15)]
    [TestCase(6, 120, 21)]
    [TestCase(16, 100, 7)]
    [TestCase(4, 100, 25)]
    [TestCase(16, 20, 7)] // below the floor: still 112 px wide
    public void Metrics_LoupeSettings_GiveOddCellCount(int zoom, int size, int cells)
    {
        var metrics = OverlayMetrics.ForDpi(96, zoom, size);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(metrics.LoupeZoom, Is.EqualTo(zoom));
            Assert.That(metrics.LoupeCells, Is.EqualTo(cells), "odd, so the cursor pixel is centred");
            Assert.That(metrics.LoupeSide, Is.EqualTo(zoom * cells));
            Assert.That(metrics.LoupeSide, Is.GreaterThanOrEqualTo(OverlayMetrics.MinLoupeSide), "room for the coordinates");
        }
    }

    private static bool SelectionChromeHoldsBorder(Rectangle selection, OverlayMetrics metrics, Rectangle outer) =>
        OverlayLayout.SelectionChrome(selection, metrics).Contains(outer);
}