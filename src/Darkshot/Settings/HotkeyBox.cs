using System.Drawing;
using Darkshot.App;
using Darkshot.Native;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Darkshot.Settings;

// "Click, then press the keys" field. Our own control because the common HOTKEY_CLASS can't take PrintScreen,
// which Windows only reports on key-up.
internal sealed unsafe class HotkeyBox : IDisposable
{
    private const ushort VkBack = 0x08;
    private const ushort VkTab = 0x09;
    private const ushort VkReturn = 0x0D;
    private const ushort VkShift = 0x10;
    private const ushort VkControl = 0x11;
    private const ushort VkMenu = 0x12;
    private const ushort VkEscape = 0x1B;
    private const ushort VkSnapshot = 0x2C;
    private const ushort VkDelete = 0x2E;
    private const ushort VkLWin = 0x5B;
    private const ushort VkRWin = 0x5C;
    private const nint DlgcWantAllKeys = 0x0004;
    private const uint Accent = 0x00F65C8B; // COLORREF #8B5CF6

    private readonly NativeWindow _window;
    private readonly HFONT _font;
    private readonly HBRUSH _accent;
    private bool _focused;

    public HotkeyBox(HWND parent, Rectangle bounds, HFONT font, Hotkey? value)
    {
        _font = font;
        Value = value;
        _accent = PInvoke.CreateSolidBrush(new COLORREF(Accent));
        var options = new WindowOptions(
            Style: WINDOW_STYLE.WS_CHILD | WINDOW_STYLE.WS_VISIBLE | WINDOW_STYLE.WS_TABSTOP,
            Bounds: bounds,
            Parent: parent,
            Background: (nint)SYS_COLOR_INDEX.COLOR_WINDOW + 1);
        _window = new NativeWindow("Darkshot.HotkeyBox", options, HandleMessage);
    }

    public HWND Handle => _window.Handle;

    public Hotkey? Value { get; private set; }

    public void Dispose()
    {
        _window.Dispose();
        PInvoke.DeleteObject(new HGDIOBJ(_accent.Value));
    }

    private static HotkeyModifiers HeldModifiers()
    {
        static bool Down(ushort key) => PInvoke.GetKeyState(key) < 0;
        var modifiers = HotkeyModifiers.None;
        modifiers |= Down(VkControl) ? HotkeyModifiers.Control : 0;
        modifiers |= Down(VkMenu) ? HotkeyModifiers.Alt : 0;
        modifiers |= Down(VkShift) ? HotkeyModifiers.Shift : 0;
        modifiers |= Down(VkLWin) || Down(VkRWin) ? HotkeyModifiers.Win : 0;
        return modifiers;
    }

    private nint? HandleMessage(uint msg, WPARAM wParam, LPARAM lParam)
    {
        switch (msg)
        {
            case PInvoke.WM_GETDLGCODE:
                // Tab, Esc and Enter stay with the dialog (focus moves, Cancel, OK); every other key is ours.
                var message = (MSG*)lParam.Value;
                return message is not null && message->message == PInvoke.WM_KEYDOWN && (ushort)message->wParam.Value is VkTab or VkEscape or VkReturn
                    ? 0
                    : DlgcWantAllKeys;
            case PInvoke.WM_LBUTTONDOWN:
                PInvoke.SetFocus(_window.Handle);
                return 0;
            case PInvoke.WM_SETFOCUS or PInvoke.WM_KILLFOCUS:
                _focused = msg == PInvoke.WM_SETFOCUS;
                Repaint();
                return 0;
            case PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN:
                Press((ushort)wParam.Value);
                return 0;
            case PInvoke.WM_KEYUP or PInvoke.WM_SYSKEYUP when (ushort)wParam.Value == VkSnapshot:
                Press(VkSnapshot);
                return 0;
            case PInvoke.WM_CHAR or PInvoke.WM_SYSCHAR:
                return 0; // no beep for Alt+key "mnemonics"
            case PInvoke.WM_PAINT:
                Paint();
                return 0;
            default:
                return null;
        }
    }

    private void Press(ushort key)
    {
        var modifiers = HeldModifiers();
        if (key is VkBack or VkDelete && modifiers == HotkeyModifiers.None)
        {
            Value = null; // no hotkey for this action
        }
        else if (OptionsRules.FromKeyPress(key, modifiers) is { } hotkey)
        {
            Value = hotkey;
        }
        else
        {
            return; // a modifier on its own, or a key we can't name
        }

        Repaint();
    }

    private void Repaint() => PInvoke.InvalidateRect(_window.Handle, (RECT*)null, true);

    private void Paint()
    {
        PAINTSTRUCT paint;
        var dc = PInvoke.BeginPaint(_window.Handle, &paint);
        RECT client;
        PInvoke.GetClientRect(_window.Handle, &client);
        PInvoke.FillRect(dc, &client, PInvoke.GetSysColorBrush(SYS_COLOR_INDEX.COLOR_WINDOW));
        PInvoke.FrameRect(dc, &client, _focused ? _accent : PInvoke.GetSysColorBrush(SYS_COLOR_INDEX.COLOR_GRAYTEXT));

        var text = Value?.ToString() ?? (_focused ? "Press a key…" : "None");
        var previous = PInvoke.SelectObject(dc, new HGDIOBJ(_font.Value));
        PInvoke.SetBkMode(dc, BACKGROUND_MODE.TRANSPARENT);
        PInvoke.SetTextColor(dc, new COLORREF(PInvoke.GetSysColor(Value is null ? SYS_COLOR_INDEX.COLOR_GRAYTEXT : SYS_COLOR_INDEX.COLOR_WINDOWTEXT)));
        var inner = client with { left = client.left + 6 };
        fixed (char* chars = text)
        {
            PInvoke.DrawText(dc, chars, text.Length, &inner, DRAW_TEXT_FORMAT.DT_SINGLELINE | DRAW_TEXT_FORMAT.DT_VCENTER | DRAW_TEXT_FORMAT.DT_NOPREFIX);
        }

        PInvoke.SelectObject(dc, previous);
        PInvoke.EndPaint(_window.Handle, &paint);
    }
}