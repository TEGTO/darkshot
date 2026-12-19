using Darkshot.App;
using Darkshot.Native;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Darkshot.Settings;

// "Click, then press the keys" field that looks and behaves like a text box: sunken edge, caret while focused, and the
// modifiers held so far ("Ctrl+Shift+") shown live. Our own control because the common HOTKEY_CLASS can't take
// PrintScreen, which Windows only reports on key-up.
internal sealed unsafe class HotkeyBox : IDisposable
{
    private const ushort VkTab = 0x09;
    private const ushort VkReturn = 0x0D;
    private const ushort VkShift = 0x10;
    private const ushort VkControl = 0x11;
    private const ushort VkMenu = 0x12;
    private const ushort VkEscape = 0x1B;
    private const ushort VkSnapshot = 0x2C;
    private const ushort VkLWin = 0x5B;
    private const ushort VkRWin = 0x5C;
    private const nint DlgcWantAllKeys = 0x0004;
    private const uint Accent = 0x00F65C8B; // COLORREF #8B5CF6
    private const int Padding = 4;

    private readonly NativeWindow _window;
    private readonly HFONT _font;
    private readonly HBRUSH _accent;
    private HotkeyModifiers _held;
    private bool _focused;

    public HotkeyBox(HWND parent, Rectangle bounds, HFONT font, Hotkey value)
    {
        _font = font;
        Value = value;
        _accent = PInvoke.CreateSolidBrush(new COLORREF(Accent));
        var options = new WindowOptions(
            ExStyle: WINDOW_EX_STYLE.WS_EX_CLIENTEDGE,
            Style: WINDOW_STYLE.WS_CHILD | WINDOW_STYLE.WS_VISIBLE | WINDOW_STYLE.WS_TABSTOP,
            Bounds: bounds,
            Parent: parent,
            Background: (nint)SYS_COLOR_INDEX.COLOR_WINDOW + 1);
        _window = new NativeWindow("Darkshot.HotkeyBox", options, HandleMessage);
    }

    public HWND Handle => _window.Handle;

    public Hotkey Value { get; private set; }

    // What the box shows: the half-typed combination while modifiers are held, else the value.
    internal string Text => _focused && _held != HotkeyModifiers.None ? Preview(_held) : Value.ToString();

    public void Dispose()
    {
        _window.Dispose();
        PInvoke.DeleteObject(new HGDIOBJ(_accent.Value));
    }

    internal static string Preview(HotkeyModifiers held) => new Hotkey(held, 0x2C).ToString().Replace("PrintScreen", string.Empty, StringComparison.Ordinal);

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
            case PInvoke.WM_SETFOCUS:
                _focused = true;
                PInvoke.CreateCaret(_window.Handle, HBITMAP.Null, 1, CaretHeight());
                Repaint();
                return 0;
            case PInvoke.WM_KILLFOCUS:
                _focused = false;
                _held = HotkeyModifiers.None;
                PInvoke.DestroyCaret();
                Repaint();
                return 0;
            case PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN:
                Press((ushort)wParam.Value);
                return 0;
            case PInvoke.WM_KEYUP or PInvoke.WM_SYSKEYUP:
                if ((ushort)wParam.Value == VkSnapshot)
                {
                    Press(VkSnapshot);
                }
                else
                {
                    Hold(HeldModifiers());
                }

                return 0;
            case PInvoke.WM_CHAR or PInvoke.WM_SYSCHAR:
                return 0; // no beep for Alt+key "mnemonics"
            case PInvoke.WM_ENABLE:
                Repaint();
                return 0;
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
        if (OptionsRules.FromKeyPress(key, modifiers) is { } hotkey)
        {
            Value = hotkey;
            Hold(HotkeyModifiers.None);
        }
        else
        {
            Hold(modifiers); // a modifier on its own, or a key we can't name: show what is held so far
        }
    }

    private void Hold(HotkeyModifiers held)
    {
        _held = held;
        Repaint();
    }

    private int CaretHeight()
    {
        RECT client;
        PInvoke.GetClientRect(_window.Handle, &client);
        return Math.Max(1, client.bottom - (2 * Padding));
    }

    private void Repaint() => PInvoke.InvalidateRect(_window.Handle, (RECT*)null, true);

    private void Paint()
    {
        PAINTSTRUCT paint;
        var dc = PInvoke.BeginPaint(_window.Handle, &paint);
        RECT client;
        PInvoke.GetClientRect(_window.Handle, &client);
        var enabled = PInvoke.IsWindowEnabled(_window.Handle);
        _ = PInvoke.FillRect(dc, &client, PInvoke.GetSysColorBrush(enabled ? SYS_COLOR_INDEX.COLOR_WINDOW : SYS_COLOR_INDEX.COLOR_BTNFACE));
        if (_focused)
        {
            _ = PInvoke.FrameRect(dc, &client, _accent);
        }

        var text = Text;
        var previous = PInvoke.SelectObject(dc, new HGDIOBJ(_font.Value));
        PInvoke.SetBkMode(dc, BACKGROUND_MODE.TRANSPARENT);
        PInvoke.SetTextColor(dc, new COLORREF(PInvoke.GetSysColor(enabled ? SYS_COLOR_INDEX.COLOR_WINDOWTEXT : SYS_COLOR_INDEX.COLOR_GRAYTEXT)));
        var inner = client with { left = client.left + Padding };
        SIZE extent;
        fixed (char* chars = text)
        {
            _ = PInvoke.DrawText(dc, chars, text.Length, &inner, DRAW_TEXT_FORMAT.DT_SINGLELINE | DRAW_TEXT_FORMAT.DT_VCENTER | DRAW_TEXT_FORMAT.DT_NOPREFIX);
            PInvoke.GetTextExtentPoint32W(dc, chars, text.Length, &extent);
        }

        PInvoke.SelectObject(dc, previous);
        PInvoke.EndPaint(_window.Handle, &paint);

        if (_focused)
        {
            // After the text, like an edit box waiting for input.
            PInvoke.SetCaretPos(inner.left + extent.cx + 1, Padding);
            PInvoke.ShowCaret(_window.Handle);
        }
    }
}