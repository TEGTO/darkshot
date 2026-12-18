using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Darkshot.App;

// RegisterHotKey instead of a low-level keyboard hook: a hook wakes the process on every keystroke system-wide.
internal sealed class HotkeyRegistry(HWND owner) : IDisposable
{
    private readonly HashSet<int> _registered = [];

    public bool Register(AppCommand command, Hotkey hotkey)
    {
        var modifiers = (HOT_KEY_MODIFIERS)hotkey.Modifiers | HOT_KEY_MODIFIERS.MOD_NOREPEAT;
        if (!PInvoke.RegisterHotKey(owner, (int)command, modifiers, hotkey.VirtualKey))
        {
            return false;
        }

        _registered.Add((int)command);
        return true;
    }

    // Returns the bindings another app already holds; the rest are registered.
    public IReadOnlyList<AppCommand> RegisterAll(IReadOnlyDictionary<AppCommand, Hotkey> bindings) =>
        bindings.Where(b => !Register(b.Key, b.Value)).Select(b => b.Key).ToList();

    public void UnregisterAll()
    {
        foreach (var id in _registered)
        {
            PInvoke.UnregisterHotKey(owner, id);
        }

        _registered.Clear();
    }

    public void Dispose() => UnregisterAll();
}