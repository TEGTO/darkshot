namespace Darkshot.App;

internal static class HotkeyDefaults
{
    public static IReadOnlyDictionary<AppCommand, Hotkey> Bindings { get; } = new Dictionary<AppCommand, Hotkey>
    {
        [AppCommand.CaptureRegion] = Hotkey.PrintScreen(),
        [AppCommand.CaptureFullscreen] = Hotkey.PrintScreen(HotkeyModifiers.Shift),
        [AppCommand.CaptureWindow] = Hotkey.PrintScreen(HotkeyModifiers.Alt),
        [AppCommand.RepeatRegion] = Hotkey.PrintScreen(HotkeyModifiers.Control),
    };
}