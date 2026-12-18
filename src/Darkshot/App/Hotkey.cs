using System.Diagnostics.CodeAnalysis;

namespace Darkshot.App;

// Values match the Win32 MOD_* flags so they pass straight to RegisterHotKey.
[Flags]
internal enum HotkeyModifiers : uint
{
    None = 0,
    Alt = 0x1,
    Control = 0x2,
    Shift = 0x4,
    Win = 0x8,
}

internal readonly record struct Hotkey(HotkeyModifiers Modifiers, uint VirtualKey)
{
    private const uint PrintScreenKey = 0x2C;

    private static readonly (HotkeyModifiers Modifier, string Name)[] ModifierNames =
    [
        (HotkeyModifiers.Control, "Ctrl"),
        (HotkeyModifiers.Alt, "Alt"),
        (HotkeyModifiers.Shift, "Shift"),
        (HotkeyModifiers.Win, "Win"),
    ];

    public static Hotkey PrintScreen(HotkeyModifiers modifiers = HotkeyModifiers.None) => new(modifiers, PrintScreenKey);

    public static bool TryParse(string? text, [NotNullWhen(true)] out Hotkey? hotkey)
    {
        hotkey = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        var modifiers = HotkeyModifiers.None;
        foreach (var part in parts[..^1])
        {
            var match = Array.Find(ModifierNames, m => m.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
            if (match.Name is null || modifiers.HasFlag(match.Modifier))
            {
                return false;
            }

            modifiers |= match.Modifier;
        }

        if (!TryParseKey(parts[^1], out var key))
        {
            return false;
        }

        hotkey = new Hotkey(modifiers, key);
        return true;
    }

    public override string ToString()
    {
        var modifiers = Modifiers;
        var names = ModifierNames.Where(m => modifiers.HasFlag(m.Modifier)).Select(m => m.Name);
        return string.Join('+', names.Append(KeyName(VirtualKey)));
    }

    private static bool TryParseKey(string name, out uint key)
    {
        key = 0;
        if (name.Equals("PrintScreen", StringComparison.OrdinalIgnoreCase))
        {
            key = PrintScreenKey;
        }
        else if (name.Length == 1 && char.IsAsciiLetterOrDigit(name[0]))
        {
            key = char.ToUpperInvariant(name[0]);
        }
        else if (name.Length is 2 or 3 && name[0] is 'F' or 'f' && int.TryParse(name[1..], out var n) && n is >= 1 and <= 24)
        {
            key = (uint)(0x70 + n - 1);
        }

        return key != 0;
    }

    private static string KeyName(uint key) => key switch
    {
        PrintScreenKey => "PrintScreen",
        >= 0x70 and <= 0x87 => $"F{key - 0x70 + 1}",
        _ => ((char)key).ToString(),
    };
}