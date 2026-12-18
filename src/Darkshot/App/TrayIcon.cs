using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Darkshot.App;

internal sealed unsafe class TrayIcon : IDisposable
{
    private const string WindowClass = "Darkshot.Tray";
    private const uint CallbackMessage = PInvoke.WM_APP + 1;
    private const uint ExitCommandId = 1;

    private readonly HINSTANCE _instance;
    private readonly HWND _hwnd;
    private readonly HICON _icon;
    // Unmanaged callbacks can't capture `this`; the window carries a handle back to it in GWLP_USERDATA.
    private readonly GCHandle _self;
    private bool _disposed;

    public TrayIcon(string iconPath)
    {
        _instance = new HINSTANCE(PInvoke.GetModuleHandle(default(PCWSTR)).Value);

        fixed (char* className = WindowClass)
        fixed (char* title = "Darkshot")
        fixed (char* path = iconPath)
        {
            var windowClass = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = _instance,
                lpszClassName = className,
            };
            PInvoke.RegisterClassEx(&windowClass);

            // Hidden top-level window rather than message-only: TrackPopupMenu needs a window that can take foreground.
            _hwnd = PInvoke.CreateWindowEx(0, className, title, 0, 0, 0, 0, 0, HWND.Null, HMENU.Null, _instance, null);
            _self = GCHandle.Alloc(this);
            PInvoke.SetWindowLongPtr(_hwnd, WINDOW_LONG_PTR_INDEX.GWLP_USERDATA, GCHandle.ToIntPtr(_self));

            var size = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXSMICON);
            _icon = new HICON(PInvoke.LoadImage(HINSTANCE.Null, path, GDI_IMAGE_TYPE.IMAGE_ICON, size, size, IMAGE_FLAGS.LR_LOADFROMFILE).Value);
        }

        var data = CreateData();
        data.uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE | NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP;
        data.uCallbackMessage = CallbackMessage;
        data.hIcon = _icon;
        data.szTip = "Darkshot";
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_ADD, &data);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        var data = CreateData();
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, &data);
        PInvoke.DestroyWindow(_hwnd);
        _self.Free();
        PInvoke.DestroyIcon(_icon);
        fixed (char* className = WindowClass)
        {
            PInvoke.UnregisterClass(className, _instance);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WndProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        var self = PInvoke.GetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWLP_USERDATA);
        if (self != 0 && GCHandle.FromIntPtr(self).Target is TrayIcon tray)
        {
            if (msg == CallbackMessage && (uint)lParam.Value == PInvoke.WM_RBUTTONUP)
            {
                tray.ShowMenu();
                return default;
            }

            if (msg == PInvoke.WM_COMMAND && (wParam.Value & 0xFFFF) == ExitCommandId)
            {
                PInvoke.PostQuitMessage(0);
                return default;
            }
        }

        return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    private NOTIFYICONDATAW CreateData() => new()
    {
        cbSize = (uint)sizeof(NOTIFYICONDATAW),
        hWnd = _hwnd,
        uID = 1,
    };

    private void ShowMenu()
    {
        var menu = PInvoke.CreatePopupMenu();
        fixed (char* exit = "Exit")
        {
            PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_STRING, ExitCommandId, exit);
        }

        System.Drawing.Point cursor;
        PInvoke.GetCursorPos(&cursor);
        // Without foreground + the trailing WM_NULL the menu won't close when the user clicks elsewhere (KB135788).
        PInvoke.SetForegroundWindow(_hwnd);
        PInvoke.TrackPopupMenu(menu, TRACK_POPUP_MENU_FLAGS.TPM_RIGHTBUTTON, cursor.X, cursor.Y, 0, _hwnd, null);
        PInvoke.PostMessage(_hwnd, PInvoke.WM_NULL, default, default);
        PInvoke.DestroyMenu(menu);
    }
}