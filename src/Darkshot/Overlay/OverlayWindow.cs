using System.Drawing;
using Darkshot.Capture;
using Darkshot.Native;
using Darkshot.Output;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Darkshot.Overlay;

// Full virtual-screen, topmost window showing the frozen capture. Owns the capture and frees it on dispose.
internal sealed unsafe class OverlayWindow : IDisposable
{
    public delegate void FinishedHandler(OverlayAction action, Rectangle? selection);

    private const ushort VkReturn = 0x0D;
    private const ushort VkShift = 0x10;
    private const ushort VkControl = 0x11;
    private const ushort VkC = 0x43;
    private const ushort VkS = 0x53;
    private const ushort VkEscape = 0x1B;
    private const ushort VkLeft = 0x25;
    private const ushort VkUp = 0x26;
    private const ushort VkRight = 0x27;
    private const ushort VkDown = 0x28;
    private const uint HitClient = 1;

    private readonly CapturedScreen _capture;
    private readonly FinishedHandler _onFinished;
    private readonly NativeWindow _window;
    private readonly OverlayMetrics _metrics;
    private readonly OverlayRenderer _renderer;
    private readonly OverlayState _state;
    private OverlayFrame _frame;
    private bool _finished;
    private bool _disposed;

    public OverlayWindow(CapturedScreen capture, FinishedHandler onFinished)
    {
        _capture = capture;
        _onFinished = onFinished;
        PInvoke.BufferedPaintInit();

        var options = new WindowOptions(
            WNDCLASS_STYLES.CS_DBLCLKS,
            WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW,
            WINDOW_STYLE.WS_POPUP,
            capture.ScreenBounds);
        _window = new NativeWindow("Darkshot.Overlay", options, HandleMessage);

        var dpi = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 14393) ? PInvoke.GetDpiForWindow(_window.Handle) : 96u;
        _metrics = OverlayMetrics.ForDpi(dpi);
        _renderer = new OverlayRenderer(capture, _metrics, dpi);
        _state = new OverlayState(new Rectangle(Point.Empty, capture.ScreenBounds.Size), _metrics.HandleSize);

        System.Drawing.Point cursor;
        PInvoke.GetCursorPos(&cursor);
        _state.MouseMove(ToClient(cursor));
        _frame = BuildFrame();
    }

    public HWND Handle => _window.Handle;

    internal OverlayState State => _state;

    public void Show()
    {
        PInvoke.ShowWindow(_window.Handle, SHOW_WINDOW_CMD.SW_SHOW);
        PInvoke.SetForegroundWindow(_window.Handle);
        PInvoke.UpdateWindow(_window.Handle);
    }

    // Back to editing, e.g. after the Save dialog was cancelled.
    public void Resume()
    {
        _finished = false;
        Show();
    }

    public RasterImage Crop(Rectangle area) => RasterImage.Crop(_capture.OriginalPixels(), _capture.ScreenBounds.Width, area);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _window.Dispose();
        _renderer.Dispose();
        _capture.Dispose();
        PInvoke.BufferedPaintUnInit();
    }

    private static Point PointFrom(LPARAM lParam) => new((short)(lParam.Value & 0xFFFF), (short)((lParam.Value >> 16) & 0xFFFF));

    private Point ToClient(Point screen) => new(screen.X - _capture.ScreenBounds.X, screen.Y - _capture.ScreenBounds.Y);

    private nint? HandleMessage(uint msg, WPARAM wParam, LPARAM lParam)
    {
        switch (msg)
        {
            case PInvoke.WM_PAINT:
                Paint();
                return 0;
            case PInvoke.WM_ERASEBKGND:
                return 1; // the paint covers every pixel; erasing first would flash
            case PInvoke.WM_SETCURSOR when (lParam.Value & 0xFFFF) == HitClient:
                PInvoke.SetCursor(PInvoke.LoadCursor(HINSTANCE.Null, CursorFor(_state.HandleAt(_state.Cursor))));
                return 1;
            case PInvoke.WM_LBUTTONDOWN:
                PInvoke.SetCapture(_window.Handle);
                _state.MouseDown(PointFrom(lParam));
                Refresh();
                return 0;
            case PInvoke.WM_MOUSEMOVE:
                _state.MouseMove(PointFrom(lParam));
                Refresh();
                return 0;
            case PInvoke.WM_LBUTTONUP:
                PInvoke.ReleaseCapture();
                _state.MouseUp(PointFrom(lParam));
                Refresh();
                return 0;
            case PInvoke.WM_LBUTTONDBLCLK:
                Finish(_state.DoubleClick(PointFrom(lParam)));
                return 0;
            case PInvoke.WM_RBUTTONUP:
                Finish(_state.Cancel());
                Refresh();
                return 0;
            case PInvoke.WM_KEYDOWN when KeyFrom(wParam) is { } key:
                Finish(_state.KeyDown(key, PInvoke.GetKeyState(VkShift) < 0, PInvoke.GetKeyState(VkControl) < 0));
                Refresh();
                return 0;
            case PInvoke.WM_DISPLAYCHANGE:
                // The frozen frame no longer matches the monitor layout.
                Finish(OverlayAction.Close);
                return 0;
            default:
                return null;
        }
    }

    private static OverlayKey? KeyFrom(WPARAM wParam) => (ushort)wParam.Value switch
    {
        VkEscape => OverlayKey.Escape,
        VkReturn => OverlayKey.Enter,
        VkLeft => OverlayKey.Left,
        VkUp => OverlayKey.Up,
        VkRight => OverlayKey.Right,
        VkDown => OverlayKey.Down,
        VkC => OverlayKey.C,
        VkS => OverlayKey.S,
        _ => null,
    };

    private PCWSTR CursorFor(SelectionHandle hit)
    {
        if (_state.Mode == OverlayMode.Moving)
        {
            return PInvoke.IDC_SIZEALL;
        }

        return hit switch
        {
            SelectionHandle.Inside => PInvoke.IDC_SIZEALL,
            SelectionHandle.TopLeft or SelectionHandle.BottomRight => PInvoke.IDC_SIZENWSE,
            SelectionHandle.TopRight or SelectionHandle.BottomLeft => PInvoke.IDC_SIZENESW,
            SelectionHandle.Top or SelectionHandle.Bottom => PInvoke.IDC_SIZENS,
            SelectionHandle.Left or SelectionHandle.Right => PInvoke.IDC_SIZEWE,
            _ => PInvoke.IDC_CROSS,
        };
    }

    private void Finish(OverlayAction action)
    {
        if (action == OverlayAction.None || _finished)
        {
            return;
        }

        _finished = true;
        PInvoke.ShowWindow(_window.Handle, SHOW_WINDOW_CMD.SW_HIDE);
        _onFinished(action, _state.Selection);
    }

    private void Refresh()
    {
        var next = BuildFrame();
        foreach (var area in OverlayFrame.DirtyRects(_frame, next))
        {
            var rect = new RECT { left = area.Left, top = area.Top, right = area.Right, bottom = area.Bottom };
            PInvoke.InvalidateRect(_window.Handle, &rect, false);
        }

        _frame = next;
    }

    private OverlayFrame BuildFrame() => OverlayFrame.Build(_state, _metrics, _renderer.MeasureLabel, MonitorAt);

    private Rectangle MonitorAt(Point client)
    {
        var screen = new System.Drawing.Point(client.X + _capture.ScreenBounds.X, client.Y + _capture.ScreenBounds.Y);
        var monitor = PInvoke.MonitorFromPoint(screen, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        PInvoke.GetMonitorInfo(monitor, &info);
        var r = info.rcMonitor;
        return Rectangle.FromLTRB(r.left - _capture.ScreenBounds.X, r.top - _capture.ScreenBounds.Y,
            r.right - _capture.ScreenBounds.X, r.bottom - _capture.ScreenBounds.Y);
    }

    private void Paint()
    {
        PAINTSTRUCT paint;
        var dc = PInvoke.BeginPaint(_window.Handle, &paint);
        var target = paint.rcPaint;
        HDC buffer;
        var bufferedPaint = PInvoke.BeginBufferedPaint(dc, &target, BP_BUFFERFORMAT.BPBF_COMPATIBLEBITMAP, null, &buffer);
        var clip = Rectangle.FromLTRB(target.left, target.top, target.right, target.bottom);
        if (bufferedPaint == 0)
        {
            _renderer.Paint(dc, clip, _state, _frame); // no buffer available: draw directly rather than not at all
        }
        else
        {
            _renderer.Paint(buffer, clip, _state, _frame);
            PInvoke.EndBufferedPaint(bufferedPaint, true);
        }

        PInvoke.EndPaint(_window.Handle, &paint);
    }
}