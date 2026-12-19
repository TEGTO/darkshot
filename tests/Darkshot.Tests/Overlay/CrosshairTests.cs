using Darkshot.Overlay;

namespace Darkshot.Tests.Overlay;

public sealed class CrosshairTests
{
    private const uint Core = 0xFFFFFFFF;
    private const uint Outline = 0xFF1E1E24;
    private const int Size = 29;
    private const int Centre = Size / 2;

    [Test]
    public void Pixels_Arms_WhiteCoreWithDarkOutline()
    {
        var pixels = Crosshair.Pixels(Size, core: 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(At(pixels, Centre, 2), Is.EqualTo(Core), "vertical arm core");
            Assert.That(At(pixels, Centre - 1, 2), Is.EqualTo(Outline), "outline left of it");
            Assert.That(At(pixels, Centre + 1, 2), Is.EqualTo(Outline), "outline right of it");
            Assert.That(At(pixels, 2, Centre), Is.EqualTo(Core), "horizontal arm core");
            Assert.That(At(pixels, 2, Centre + 1), Is.EqualTo(Outline), "outline below it");
            Assert.That(At(pixels, 2, 2), Is.Zero, "transparent between the arms");
        }
    }

    [Test]
    public void Pixels_Centre_LeftClearSoTheTargetPixelShows()
    {
        Assert.That(At(Crosshair.Pixels(Size, core: 1), Centre, Centre), Is.Zero);
    }

    [Test]
    public void Pixels_HighDpi_ThickerCore()
    {
        var pixels = Crosshair.Pixels(Size, core: 2);

        Assert.That(At(pixels, Centre - 1, 2), Is.EqualTo(Core));
    }

    private static uint At(uint[] pixels, int x, int y) => pixels[(y * Size) + x];
}