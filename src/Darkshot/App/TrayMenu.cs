namespace Darkshot.App;

internal static class TrayMenu
{
    // Options stays disabled until the Options dialog exists (M7).
    public static IReadOnlyList<TrayMenuItem> Items(IReadOnlyDictionary<AppCommand, Hotkey> bindings) =>
    [
        new(AppCommand.CaptureRegion, WithShortcut("Capture region", AppCommand.CaptureRegion, bindings)),
        new(AppCommand.CaptureFullscreen, WithShortcut("Capture fullscreen", AppCommand.CaptureFullscreen, bindings)),
        new(AppCommand.CaptureWindow, WithShortcut("Capture window", AppCommand.CaptureWindow, bindings)),
        TrayMenuItem.Separator,
        new(AppCommand.Options, "Options", Enabled: false),
        TrayMenuItem.Separator,
        new(AppCommand.Exit, "Exit"),
    ];

    // The tab makes Win32 menus right-align the shortcut text.
    private static string WithShortcut(string text, AppCommand command, IReadOnlyDictionary<AppCommand, Hotkey> bindings) =>
        bindings.TryGetValue(command, out var hotkey) ? $"{text}\t{hotkey}" : text;
}