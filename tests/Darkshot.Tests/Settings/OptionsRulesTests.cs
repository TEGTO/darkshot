using Darkshot.App;
using Darkshot.Settings;

namespace Darkshot.Tests.Settings;

public sealed class OptionsRulesTests
{
    private const string Folder = @"C:\Shots";
    private const string Pattern = AppSettings.DefaultFileNamePattern;

    [TestCase(0x2Cu)]
    [TestCase((uint)'7')]
    [TestCase((uint)'K')]
    [TestCase(0x70u)]
    [TestCase(0x87u)]
    public void FromKeyPress_NameableKey_ReturnsHotkey(uint key)
    {
        Assert.That(OptionsRules.FromKeyPress(key, HotkeyModifiers.Control), Is.EqualTo(new Hotkey(HotkeyModifiers.Control, key)));
    }

    [TestCase(0x10u)] // Shift alone
    [TestCase(0x20u)] // Space
    [TestCase(0x88u)] // past F24
    public void FromKeyPress_OtherKey_ReturnsNull(uint key)
    {
        Assert.That(OptionsRules.FromKeyPress(key, HotkeyModifiers.None), Is.Null);
    }

    [Test]
    public void Validate_Defaults_HasNoErrors()
    {
        Assert.That(OptionsRules.Validate(HotkeyDefaults.Bindings, Folder, Pattern).Any, Is.False);
    }

    [Test]
    public void Validate_SameHotkeyTwice_FlagsBoth()
    {
        var errors = OptionsRules.Validate(new Dictionary<AppCommand, Hotkey>
        {
            [AppCommand.CaptureRegion] = Hotkey.PrintScreen(),
            [AppCommand.CaptureWindow] = Hotkey.PrintScreen(),
            [AppCommand.RepeatRegion] = Hotkey.PrintScreen(HotkeyModifiers.Control),
        }, Folder, Pattern);

        Assert.That(errors.Hotkeys, Is.EquivalentTo(new Dictionary<AppCommand, string>
        {
            [AppCommand.CaptureRegion] = "Used twice",
            [AppCommand.CaptureWindow] = "Used twice",
        }));
    }

    [TestCase("None", true)]
    [TestCase("Shift", true)]
    [TestCase("Alt", false)]
    [TestCase("Win", false)]
    public void Validate_LetterHotkey_NeedsCtrlAltOrWin(string modifiers, bool refused)
    {
        var errors = OptionsRules.Validate(new Dictionary<AppCommand, Hotkey> { [AppCommand.CaptureRegion] = new(Enum.Parse<HotkeyModifiers>(modifiers), 'S') }, Folder, Pattern);

        Assert.That(errors.Hotkeys.ContainsKey(AppCommand.CaptureRegion), Is.EqualTo(refused));
    }

    [Test]
    public void Validate_FunctionKeyAlone_IsAllowed()
    {
        var errors = OptionsRules.Validate(new Dictionary<AppCommand, Hotkey> { [AppCommand.CaptureRegion] = new(HotkeyModifiers.None, 0x78) }, Folder, Pattern);

        Assert.That(errors.Any, Is.False);
    }

    [TestCase("Shots")]
    [TestCase("")]
    [TestCase(@"\Shots")]
    public void Validate_FolderNotFullPath_IsFormError(string folder)
    {
        Assert.That(OptionsRules.Validate(HotkeyDefaults.Bindings, folder, Pattern).Form, Does.Contain("full save folder"));
    }

    [Test]
    public void Validate_EmptyPattern_IsFormError()
    {
        Assert.That(OptionsRules.Validate(HotkeyDefaults.Bindings, Folder, " ").Form, Does.Contain("pattern"));
    }
}