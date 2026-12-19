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

    public static IReadOnlyList<int> LoupeZooms { get; } = [4, 6, 8, 12, 16];

    public static IReadOnlyList<(string Name, int Size)> LoupeSizes { get; } = [("Small", 100), ("Medium", 120), ("Large", 180)];

    // A hand-edited value shows as its closest choice; ties go to the smaller one.
    public static int NearestIndex(IReadOnlyList<int> choices, int value) =>
        Enumerable.Range(0, choices.Count).MinBy(i => Math.Abs(choices[i] - value));

    // Untouched, a dropdown keeps the stored value even if it is not one of the choices.
    public static int Picked(IReadOnlyList<int> choices, int index, int stored) =>
        index < 0 || index >= choices.Count || index == NearestIndex(choices, stored) ? stored : choices[index];

    // Only a hotkey the user just changed is refused when another app holds it. One that was already taken (say, by
    // Lightshot) stays as it was, unregistered like at startup, so it can't block saving everything else.
    public static IReadOnlyList<AppCommand> BlockingConflicts(
        IEnumerable<AppCommand> taken, IReadOnlyDictionary<AppCommand, Hotkey> current, IReadOnlyDictionary<AppCommand, Hotkey> proposed) =>
        [.. taken.Where(c => !current.TryGetValue(c, out var before) || before != proposed[c])];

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