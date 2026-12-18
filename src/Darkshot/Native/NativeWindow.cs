using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Darkshot.Native;

internal sealed record WindowOptions(
    WNDCLASS_STYLES ClassStyle = 0,
    WINDOW_EX_STYLE ExStyle = 0,
    WINDOW_STYLE Style = 0,
    Rectangle Bounds = default,
    HWND Parent = default,
    nint Background = 0) // class background brush, e.g. COLOR_WINDOW + 1
{
    // Not message-only (HWND_MESSAGE): TrackPopupMenu needs a window that can take foreground.
    public static WindowOptions Hidden { get; } = new();
}

// Thin Win32 window: registers its own class and forwards every message to a handler. Several windows may share a
// class name (pins): registering again, or unregistering while another one still exists, fails harmlessly.
internal sealed unsafe class NativeWindow : IDisposable
{
    // Return null to fall through to DefWindowProc.
    public delegate nint? MessageHandler(uint msg, WPARAM wParam, LPARAM lParam);

    private readonly string _className;
    private readonly HINSTANCE _instance;
    private readonly MessageHandler _handler;
    // Unmanaged callbacks can't capture `this`; the window carries a handle back to it in GWLP_USERDATA.
    private readonly GCHandle _self;
    private bool _disposed;

    public NativeWindow(string className, WindowOptions options, MessageHandler handler)
    {
        _className = className;
        _handler = handler;
        _instance = new HINSTANCE(PInvoke.GetModuleHandle(default(PCWSTR)).Value);

        fixed (char* name = className)
        {
            var windowClass = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                style = options.ClassStyle,
                lpfnWndProc = &WndProc,
                hInstance = _instance,
                lpszClassName = name,
                hbrBackground = new Windows.Win32.Graphics.Gdi.HBRUSH(options.Background),
                hCursor = PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_ARROW),
            };
            PInvoke.RegisterClassEx(&windowClass);
            var b = options.Bounds;
            Handle = PInvoke.CreateWindowEx(options.ExStyle, name, name, options.Style, b.X, b.Y, b.Width, b.Height,
                options.Parent, HMENU.Null, _instance, null);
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
        if (self != 0 && GCHandle.FromIntPtr(self).Target is NativeWindow window && window._handler(msg, wParam, lParam) is { } result)
        {
            return new LRESULT(result);
        }

        return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
    }
}