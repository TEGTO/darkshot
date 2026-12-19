using Darkshot.App;
using Darkshot.Settings;

namespace Darkshot.Tests.Settings;

public sealed class HotkeyBoxTests
{
    [Test]
    public void Preview_HeldModifiers_EndWithPlus()
    {
        Assert.That(HotkeyBox.Preview(HotkeyModifiers.Control | HotkeyModifiers.Shift), Is.EqualTo("Ctrl+Shift+"));
    }
}