using Darkshot.App;

namespace Darkshot.Settings;

internal sealed record OptionsErrors(IReadOnlyDictionary<AppCommand, string> Hotkeys, string? Form)
{
    public static OptionsErrors None { get; } = new(new Dictionary<AppCommand, string>(), null);

    public bool Any => Hotkeys.Count > 0 || Form is not null;
}

// What the Options dialog accepts. Pure, so every rule is unit tested; registering with Windows happens after.
internal static class OptionsRules
{
    private const uint PrintScreenKey = 0x2C;

    // The keys Hotkey can name: PrintScreen, 0–9, A–Z, F1–F24.
    public static Hotkey? FromKeyPress(uint virtualKey, HotkeyModifiers modifiers) =>
        virtualKey is PrintScreenKey or (>= '0' and <= '9') or (>= 'A' and <= 'Z') or (>= 0x70 and <= 0x87)
            ? new Hotkey(modifiers, virtualKey)
            : null;

    public static OptionsErrors Validate(IReadOnlyDictionary<AppCommand, Hotkey> hotkeys, string saveFolder, string fileNamePattern)
    {
        var errors = new Dictionary<AppCommand, string>();
        foreach (var (command, hotkey) in hotkeys)
        {
            if (Problem(hotkey) is { } problem)
            {
                errors[command] = problem;
            }
            else if (hotkeys.Any(other => other.Key != command && other.Value == hotkey))
            {
                errors[command] = "Used twice";
            }
        }

        string? form = null;
        if (!Path.IsPathFullyQualified(saveFolder.Trim()))
        {
            form = "Choose a full save folder path, e.g. C:\\Pictures\\Darkshot.";
        }
        else if (string.IsNullOrWhiteSpace(fileNamePattern))
        {
            form = "The file name pattern can't be empty.";
        }

        return new OptionsErrors(errors, form);
    }

    // A bare letter or digit would be taken from every app the user types in.
    private static string? Problem(Hotkey hotkey) =>
        hotkey.VirtualKey is (>= '0' and <= '9') or (>= 'A' and <= 'Z')
        && (hotkey.Modifiers & (HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Win)) == 0
            ? "Add Ctrl, Alt or Win"
            : null;
}