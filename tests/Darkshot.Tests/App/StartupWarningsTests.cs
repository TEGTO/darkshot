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
}