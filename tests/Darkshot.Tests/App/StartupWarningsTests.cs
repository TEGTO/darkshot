using Darkshot.App;

namespace Darkshot.Tests.App;

public sealed class StartupWarningsTests
{
    [Test]
    public void Build_NothingWrong_ReturnsNull()
    {
        Assert.That(StartupWarnings.Build([], printScreenOpensSnippingTool: false), Is.Null);
    }

    [Test]
    public void Build_FailedHotkeys_ListsThem()
    {
        var warning = StartupWarnings.Build([Hotkey.PrintScreen(), Hotkey.PrintScreen(HotkeyModifiers.Alt)], false);

        Assert.That(warning, Is.EqualTo("Hotkeys used by another app: PrintScreen, Alt+PrintScreen."));
    }

    [Test]
    public void Build_SnippingToolOnly_ReturnsHint()
    {
        Assert.That(StartupWarnings.Build([], printScreenOpensSnippingTool: true), Is.EqualTo(StartupWarnings.SnippingToolHint));
    }

    [Test]
    public void Build_Both_PutsHotkeysFirstThenHint()
    {
        var warning = StartupWarnings.Build([Hotkey.PrintScreen()], true);

        Assert.That(warning, Is.EqualTo($"Hotkeys used by another app: PrintScreen.{Environment.NewLine}{StartupWarnings.SnippingToolHint}"));
    }

    [Test]
    public void Welcome_RegionHotkeyBound_NamesIt()
    {
        Assert.That(StartupWarnings.Welcome(HotkeyDefaults.Bindings), Does.Contain("Press PrintScreen to capture"));
    }

    [Test]
    public void Welcome_NoRegionHotkey_PointsAtTheIcon()
    {
        Assert.That(StartupWarnings.Welcome(new Dictionary<AppCommand, Hotkey>()), Does.StartWith("Darkshot runs in the tray. Click the icon"));
    }
}