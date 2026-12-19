using Darkshot.Overlay;
using System.Drawing;

namespace Darkshot.Tests.Overlay;

public sealed class LoupeTextTests
{
    [Test]
    public void Describe_BgraPixel_ShowsScreenPointAndRgbHex()
    {
        var text = LoupeText.Describe(new Point(-1280, 45), 0xFF8B5CF6);

        Assert.That(text, Is.EqualTo("-1280, 45\n#8B5CF6"));
    }

    [Test]
    public void Size_Selection_UsesMultiplicationSign()
    {
        Assert.That(LoupeText.Size(new Rectangle(0, 0, 1920, 1080)), Is.EqualTo("1920 × 1080"));
    }
}