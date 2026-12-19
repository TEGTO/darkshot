using Darkshot.App;

namespace Darkshot.Tests.App;

public sealed class HotkeyTests
{
    [TestCase("PrintScreen", 0u, 0x2Cu)]
    [TestCase("shift+printscreen", 0x4u, 0x2Cu)]
    [TestCase("Ctrl+Alt+A", 0x3u, 0x41u)]
    [TestCase("Win + 5", 0x8u, 0x35u)]
    [TestCase("Ctrl+F1", 0x2u, 0x70u)]
    [TestCase("F24", 0u, 0x87u)]
    [TestCase("home", 0u, 0x24u)]
    [TestCase("Ctrl+Num0", 0x2u, 0x60u)]
    [TestCase("NumAdd", 0u, 0x6Bu)]
    public void TryParse_ValidText_ReturnsHotkey(string text, uint win32Modifiers, uint key)
    {
        var parsed = Hotkey.TryParse(text, out var hotkey);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parsed, Is.True);
            Assert.That(hotkey, Is.EqualTo(new Hotkey((HotkeyModifiers)win32Modifiers, key)));
        }
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("Ctrl+")]
    [TestCase("Ctrl+Ctrl+A")]
    [TestCase("Hyper+A")]
    [TestCase("F25")]
    [TestCase("F0")]
    [TestCase("Escape")]
    public void TryParse_InvalidText_ReturnsFalse(string? text)
    {
        var parsed = Hotkey.TryParse(text, out var hotkey);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parsed, Is.False);
            Assert.That(hotkey, Is.Null);
        }
    }

    [TestCase("PrintScreen")]
    [TestCase("Ctrl+Alt+Shift+Win+F12")]
    [TestCase("Alt+Z")]
    [TestCase("Home")]
    [TestCase("Ctrl+Num9")]
    [TestCase("NumDivide")]
    public void ToString_ParsedHotkey_RoundTrips(string text)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Hotkey.TryParse(text, out var hotkey), Is.True);
            Assert.That(hotkey.ToString(), Is.EqualTo(text));
        }
    }

    [Test]
    public void ToString_ModifiersInAnyOrder_UsesCanonicalOrder()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Hotkey.TryParse("shift+win+alt+ctrl+printscreen", out var hotkey), Is.True);
            Assert.That(hotkey.ToString(), Is.EqualTo("Ctrl+Alt+Shift+Win+PrintScreen"));
        }
    }
}