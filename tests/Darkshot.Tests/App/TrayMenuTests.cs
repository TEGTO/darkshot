using Darkshot.App;

namespace Darkshot.Tests.App;

public sealed class TrayMenuTests
{
    [Test]
    public void Items_DefaultBindings_MatchLightshotStyleMenu()
    {
        var items = TrayMenu.Items(HotkeyDefaults.Bindings);

        Assert.That(items.Select(i => i.Text), Is.EqualTo(new[]
        {
            "Capture region\tPrintScreen",
            "Capture fullscreen\tShift+PrintScreen",
            "Capture window\tAlt+PrintScreen",
            string.Empty,
            "Options",
            string.Empty,
            "Exit",
        }));
    }

    [Test]
    public void Items_UnboundCommand_HasNoShortcutText()
    {
        var items = TrayMenu.Items(new Dictionary<AppCommand, Hotkey>());

        Assert.That(items[0].Text, Is.EqualTo("Capture region"));
    }

    [Test]
    public void Items_Options_IsDisabledUntilDialogExists()
    {
        var options = TrayMenu.Items(HotkeyDefaults.Bindings).Single(i => i.Command == AppCommand.Options);

        Assert.That(options.Enabled, Is.False);
    }
}