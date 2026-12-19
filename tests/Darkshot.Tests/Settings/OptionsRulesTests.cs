using Darkshot.App;
using Darkshot.Settings;

namespace Darkshot.Tests.Settings;

public sealed class OptionsRulesTests
{
    private const string Folder = @"C:\Shots";
    private const string Pattern = AppSettings.DefaultFileNamePattern;

    [TestCase(0x2Cu)]
    [TestCase(0x24u)]
    [TestCase(0x0Cu)] // numpad 5 without NumLock
    [TestCase(0x60u)]
    [TestCase(0x6Fu)]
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
    [TestCase(0x6Cu)] // separator, on no common keyboard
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

    [TestCase(0x25u)]
    [TestCase(0x28u)]
    [TestCase(0x2Eu)]
    public void Validate_ArrowOrDeleteAlone_IsRefused(uint key)
    {
        var errors = OptionsRules.Validate(new Dictionary<AppCommand, Hotkey> { [AppCommand.CaptureRegion] = new(HotkeyModifiers.None, key) }, Folder, Pattern);

        Assert.That(errors.Hotkeys.ContainsKey(AppCommand.CaptureRegion), Is.True);
    }

    [TestCase(0x78u)] // F9
    [TestCase(0x24u)] // Home
    [TestCase(0x67u)] // Num7
    public void Validate_FunctionHomeOrNumpadKeyAlone_IsAllowed(uint key)
    {
        var errors = OptionsRules.Validate(new Dictionary<AppCommand, Hotkey> { [AppCommand.CaptureRegion] = new(HotkeyModifiers.None, key) }, Folder, Pattern);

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

    [TestCase(8, 2)]
    [TestCase(10, 2)]
    [TestCase(11, 3)]
    [TestCase(1, 0)]
    [TestCase(99, 4)]
    public void NearestIndex_Value_PicksClosestZoom(int value, int index)
    {
        Assert.That(OptionsRules.NearestIndex(OptionsRules.LoupeZooms, value), Is.EqualTo(index));
    }

    [TestCase(2, 10, 10)] // untouched: the hand-edited 10 shows as 8× and stays 10
    [TestCase(3, 10, 12)]
    [TestCase(-1, 10, 10)]
    [TestCase(0, 8, 4)]
    public void Picked_Selection_KeepsStoredUnlessChanged(int index, int stored, int expected)
    {
        Assert.That(OptionsRules.Picked(OptionsRules.LoupeZooms, index, stored), Is.EqualTo(expected));
    }

    [Test]
    public void BlockingConflicts_UnchangedTakenHotkey_DoesNotBlock()
    {
        var current = HotkeyDefaults.Bindings;
        var proposed = new Dictionary<AppCommand, Hotkey>(current) { [AppCommand.CaptureWindow] = new(HotkeyModifiers.Control, 0x78) };

        var blocking = OptionsRules.BlockingConflicts([AppCommand.CaptureFullscreen, AppCommand.CaptureWindow], current, proposed);

        Assert.That(blocking, Is.EqualTo([AppCommand.CaptureWindow]), "Shift+PrintScreen held by Lightshot was already so; only the new combo is refused");
    }

    [Test]
    public void BlockingConflicts_NewlyEnabledTakenHotkey_Blocks()
    {
        var proposed = new Dictionary<AppCommand, Hotkey> { [AppCommand.RepeatRegion] = Hotkey.PrintScreen(HotkeyModifiers.Control) };

        Assert.That(OptionsRules.BlockingConflicts([AppCommand.RepeatRegion], new Dictionary<AppCommand, Hotkey>(), proposed), Has.Count.EqualTo(1));
    }
}