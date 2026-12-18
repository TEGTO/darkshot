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

    public void Dispose()
    {
        foreach (var id in _registered)
        {
            PInvoke.UnregisterHotKey(owner, id);
        }

        _registered.Clear();
    }
}