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

    // Words, not symbols, for the numpad operators: '+' separates the parts of a hotkey.
    private static readonly Dictionary<uint, string> NamedKeys = new()
    {
        [PrintScreenKey] = "PrintScreen",
        [0x0C] = "Clear",
        [0x21] = "PageUp",
        [0x22] = "PageDown",
        [0x23] = "End",
        [0x24] = "Home",
        [0x25] = "Left",
        [0x26] = "Up",
        [0x27] = "Right",
        [0x28] = "Down",
        [0x2D] = "Insert",
        [0x2E] = "Delete",
        [0x60] = "Num0",
        [0x61] = "Num1",
        [0x62] = "Num2",
        [0x63] = "Num3",
        [0x64] = "Num4",
        [0x65] = "Num5",
        [0x66] = "Num6",
        [0x67] = "Num7",
        [0x68] = "Num8",
        [0x69] = "Num9",
        [0x6A] = "NumMultiply",
        [0x6B] = "NumAdd",
        [0x6D] = "NumSubtract",
        [0x6E] = "NumDecimal",
        [0x6F] = "NumDivide",
    };

    public static Hotkey PrintScreen(HotkeyModifiers modifiers = HotkeyModifiers.None) => new(modifiers, PrintScreenKey);

    public static bool CanName(uint key) =>
        NamedKeys.ContainsKey(key) || key is (>= '0' and <= '9') or (>= 'A' and <= 'Z') or (>= 0x70 and <= 0x87);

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
            var (Modifier, Name) = Array.Find(ModifierNames, m => m.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
            if (Name is null || modifiers.HasFlag(Modifier))
            {
                return false;
            }

            modifiers |= Modifier;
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
        key = NamedKeys.FirstOrDefault(k => k.Value.Equals(name, StringComparison.OrdinalIgnoreCase)).Key;
        if (name.Length == 1 && char.IsAsciiLetterOrDigit(name[0]))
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
        _ when NamedKeys.TryGetValue(key, out var name) => name,
        >= 0x70 and <= 0x87 => $"F{key - 0x70 + 1}",
        _ => ((char)key).ToString(),
    };
}