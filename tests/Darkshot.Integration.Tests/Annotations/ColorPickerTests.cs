using Darkshot.Annotations;
using Windows.Win32.Foundation;

namespace Darkshot.Integration.Tests.Annotations;

// Drives the real colour dialog: it flashes on screen for a moment.
[NonParallelizable]
public sealed class ColorPickerTests
{
    [Test]
    public void Pick_Ok_ReturnsTheInitialColor()
    {
        var picker = new ColorPicker();

        var color = DialogDriver.ShowAndPress(() => picker.Pick(HWND.Null, 0x12AB34), DialogDriver.IdOk);

        Assert.That(color, Is.EqualTo(0x12AB34u));
    }

    [Test]
    public void Pick_Cancel_ReturnsNull()
    {
        var picker = new ColorPicker();

        Assert.That(DialogDriver.ShowAndPress(() => picker.Pick(HWND.Null, 0x12AB34), DialogDriver.IdCancel), Is.Null);
    }

    [Test]
    public void ToColorRef_SwapsRedAndBlue()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ColorPicker.ToColorRef(0x112233).Value, Is.EqualTo(0x332211u));
            Assert.That(ColorPicker.FromColorRef(new COLORREF(0x332211)), Is.EqualTo(0x112233u));
        }
    }
}