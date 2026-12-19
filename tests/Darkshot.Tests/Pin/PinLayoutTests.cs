using System.Drawing;
using Darkshot.Pin;

namespace Darkshot.Tests.Pin;

public sealed class PinLayoutTests
{
    [Test]
    public void Window_IsImagePlusBorderPlacedSoImageStaysPut()
    {
        var layout = new PinLayout(new Size(300, 200), ButtonSize: 21, Margin: 6);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(layout.Window, Is.EqualTo(new Size(302, 202)));
            Assert.That(PinLayout.WindowLocation(new Point(100, -50)), Is.EqualTo(new Point(99, -51)));
        }
    }

    [Test]
    public void Close_SitsInTopRightCornerInsideTheImage()
    {
        var layout = new PinLayout(new Size(300, 200), ButtonSize: 21, Margin: 6);

        Assert.That(layout.Close, Is.EqualTo(new Rectangle(302 - 1 - 6 - 21, 1 + 6, 21, 21)));
    }

    [Test]
    public void Close_TinyImage_StaysInside()
    {
        var layout = new PinLayout(new Size(10, 8), ButtonSize: 21, Margin: 6);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(layout.Close.Left, Is.EqualTo(1));
            Assert.That(layout.Close.Top, Is.EqualTo(1));
        }
    }

    [Test]
    public void ButtonAt_OnlyWhenHoveredAndOnAButton()
    {
        var layout = new PinLayout(new Size(300, 200), ButtonSize: 21, Margin: 6);
        var onButton = new Point(layout.Close.X + 5, layout.Close.Y + 5);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(layout.ButtonAt(onButton, hovered: true), Is.EqualTo(PinAction.Close));
            Assert.That(layout.ButtonAt(onButton, hovered: false), Is.Null, "invisible buttons must not swallow drags");
            Assert.That(layout.ButtonAt(new Point(50, 50), hovered: true), Is.Null);
        }
    }

    [Test]
    public void Buttons_RightToLeftFromTheCorner_EndingWithClose()
    {
        var layout = new PinLayout(new Size(300, 200), ButtonSize: 21, Margin: 6);

        var buttons = layout.Buttons().OrderBy(b => b.Area.X).ToArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(buttons.Select(b => b.Action), Is.EqualTo(PinLayout.Actions));
            Assert.That(buttons[0].Area.Right, Is.EqualTo(buttons[1].Area.Left), "a strip without gaps");
            Assert.That(layout.Strip, Is.EqualTo(Rectangle.FromLTRB(buttons[0].Area.Left, 7, layout.Close.Right, 28)));
        }
    }

    [Test]
    public void Buttons_NarrowPin_DropsFromTheLeftAndKeepsClose()
    {
        var layout = new PinLayout(new Size(60, 40), ButtonSize: 21, Margin: 6);

        Assert.That(layout.Buttons().Select(b => b.Action), Is.EqualTo(new[] { PinAction.Close, PinAction.Save }));
    }
}