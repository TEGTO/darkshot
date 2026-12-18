using System.Drawing;
using Darkshot.Pin;

namespace Darkshot.Tests.Pin;

public sealed class PinLayoutTests
{
    [Test]
    public void Window_IsImagePlusBorderPlacedSoImageStaysPut()
    {
        var layout = new PinLayout(new Size(300, 200), CloseSize: 21, CloseMargin: 6);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(layout.Window, Is.EqualTo(new Size(302, 202)));
            Assert.That(PinLayout.WindowLocation(new Point(100, -50)), Is.EqualTo(new Point(99, -51)));
        }
    }

    [Test]
    public void Close_SitsInTopRightCornerInsideTheImage()
    {
        var layout = new PinLayout(new Size(300, 200), CloseSize: 21, CloseMargin: 6);

        Assert.That(layout.Close, Is.EqualTo(new Rectangle(302 - 1 - 6 - 21, 1 + 6, 21, 21)));
    }

    [Test]
    public void Close_TinyImage_StaysInside()
    {
        var layout = new PinLayout(new Size(10, 8), CloseSize: 21, CloseMargin: 6);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(layout.Close.Left, Is.EqualTo(1));
            Assert.That(layout.Close.Top, Is.EqualTo(1));
        }
    }

    [Test]
    public void IsClose_OnlyWhenHoveredAndOnTheButton()
    {
        var layout = new PinLayout(new Size(300, 200), CloseSize: 21, CloseMargin: 6);
        var onButton = new Point(layout.Close.X + 5, layout.Close.Y + 5);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(layout.IsClose(onButton, hovered: true), Is.True);
            Assert.That(layout.IsClose(onButton, hovered: false), Is.False, "an invisible × must not swallow drags");
            Assert.That(layout.IsClose(new Point(50, 50), hovered: true), Is.False);
        }
    }
}