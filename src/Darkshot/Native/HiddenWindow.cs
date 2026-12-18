using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Darkshot.Native;

// Invisible top-level window that receives tray, hotkey and menu messages.
// Not message-only (HWND_MESSAGE): TrackPopupMenu needs a window that can take foreground.
internal sealed unsafe class HiddenWindow : IDisposable
{
    public delegate bool MessageHandler(uint msg, WPARAM wParam, LPARAM lParam);

    private readonly string _className;
    private readonly HINSTANCE _instance;
    private readonly MessageHandler _handler;
    // Unmanaged callbacks can't capture `this`; the window carries a handle back to it in GWLP_USERDATA.
    private readonly GCHandle _self;
    private bool _disposed;

    public HiddenWindow(string className, MessageHandler handler)
    {
        _className = className;
        _handler = handler;
        _instance = new HINSTANCE(PInvoke.GetModuleHandle(default(PCWSTR)).Value);

        fixed (char* name = className)
        {
            var windowClass = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = _instance,
                lpszClassName = name,
            };
            PInvoke.RegisterClassEx(&windowClass);
            Handle = PInvoke.CreateWindowEx(0, name, name, 0, 0, 0, 0, 0, HWND.Null, HMENU.Null, _instance, null);
        }

        _self = GCHandle.Alloc(this);
        PInvoke.SetWindowLongPtr(Handle, WINDOW_LONG_PTR_INDEX.GWLP_USERDATA, GCHandle.ToIntPtr(_self));
    }

    public HWND Handle { get; }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        PInvoke.DestroyWindow(Handle);
        _self.Free();
        fixed (char* name = _className)
        {
            PInvoke.UnregisterClass(name, _instance);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WndProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        var self = PInvoke.GetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWLP_USERDATA);
        if (self != 0 && GCHandle.FromIntPtr(self).Target is HiddenWindow window && window._handler(msg, wParam, lParam))
        {
            return default;
        }

        return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
    }
}