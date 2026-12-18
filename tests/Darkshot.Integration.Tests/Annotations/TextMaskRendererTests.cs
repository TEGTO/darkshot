using Darkshot.Annotations;

namespace Darkshot.Integration.Tests.Annotations;

public sealed class TextMaskRendererTests
{
    private TextMaskRenderer _renderer = null!;

    [SetUp]
    public void SetUp() => _renderer = new TextMaskRenderer();

    [TearDown]
    public void TearDown() => _renderer.Dispose();

    [Test]
    public void Render_Text_HasSolidAndEmptyAndAntiAliasedPixels()
    {
        var mask = _renderer.Render("Hello", 24);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mask.Width, Is.GreaterThan(24));
            Assert.That(mask.Height, Is.GreaterThanOrEqualTo(24));
            Assert.That(mask.Coverage, Has.Length.EqualTo(mask.Width * mask.Height));
            Assert.That(mask.Coverage, Has.Some.EqualTo(255), "glyph interiors");
            Assert.That(mask.Coverage, Has.Some.EqualTo(0), "background");
            Assert.That(mask.Coverage, Has.Some.InRange(1, 254), "grayscale anti-aliasing");
        }
    }

    [Test]
    public void Render_Empty_KeepsLineHeightForTheCaret()
    {
        var empty = _renderer.Render(string.Empty, 24);
        var text = _renderer.Render("x", 24);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(empty.Width, Is.Zero);
            Assert.That(empty.Height, Is.EqualTo(text.Height));
        }
    }

    [Test]
    public void Render_BiggerSize_IsTaller()
    {
        Assert.That(_renderer.Render("x", 40).Height, Is.GreaterThan(_renderer.Render("x", 20).Height));
    }
}