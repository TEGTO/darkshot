using Darkshot.Annotations;
using Darkshot.Capture;
using Darkshot.Native;
using Darkshot.Output;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Darkshot.Overlay;

// Full virtual-screen, topmost window showing the frozen capture. Owns the capture and frees it on dispose.
internal sealed unsafe class OverlayWindow : IDisposable
{
    public delegate void FinishedHandler(OverlayAction action, Rectangle? selection);

    private const ushort VkShift = 0x10;
    private const ushort VkControl = 0x11;
    private const uint HitClient = 1;
    private const nuint WidthReadoutTimer = 1;
    private const nuint HoldTimer = 2;
    private const uint HoldMs = 300; // press-and-hold on a group button opens its flyout
    private const int ComplexRegion = 3;
    private const int MaxRegionBytes = 1024; // header + ~60 rectangles
    private const uint WidthReadoutMs = 1000;
    private const int WheelDelta = 120;

    private static readonly Dictionary<ushort, OverlayKey> Keys = new()
    {
        [0x08] = OverlayKey.Backspace,
        [0x0D] = OverlayKey.Enter,
        [0x1B] = OverlayKey.Escape,
        [0x23] = OverlayKey.End,
        [0x24] = OverlayKey.Home,
        [0x25] = OverlayKey.Left,
        [0x26] = OverlayKey.Up,
        [0x27] = OverlayKey.Right,
        [0x28] = OverlayKey.Down,
        [0x2E] = OverlayKey.Delete,
        ['A'] = OverlayKey.A,
        ['C'] = OverlayKey.C,
        ['E'] = OverlayKey.E,
        ['F'] = OverlayKey.F,
        ['L'] = OverlayKey.L,
        ['M'] = OverlayKey.M,
        ['O'] = OverlayKey.O,
        ['P'] = OverlayKey.P,
        ['R'] = OverlayKey.R,
        ['S'] = OverlayKey.S,
        ['T'] = OverlayKey.T,
        ['Y'] = OverlayKey.Y,
        ['Z'] = OverlayKey.Z,
    };

    private readonly CapturedScreen _capture;
    private readonly FinishedHandler _onFinished;
    private readonly ColorPicker _colors;
    private readonly NativeWindow _window;
    private readonly OverlayMetrics _metrics;
    private readonly HCURSOR _crosshair;
    private readonly OverlayRenderer _renderer;
    private readonly TextMaskRenderer _text = new();
    private readonly OverlayState _state;
    private readonly OverlaySession _session;
    private OverlayFrame _frame;
    private bool _finished;
    private bool _disposed;

    public OverlayWindow(CapturedScreen capture, FinishedHandler onFinished, AnnotationStyle? style = null, ColorPicker? colors = null, int loupeZoom = 8, int loupeSize = 120, bool showLoupe = true)
    {
        _capture = capture;
        _onFinished = onFinished;
        _colors = colors ?? new ColorPicker();
        PInvoke.BufferedPaintInit();

        var options = new WindowOptions(
            WNDCLASS_STYLES.CS_DBLCLKS,
            WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW,
            WINDOW_STYLE.WS_POPUP,
            capture.ScreenBounds);
        _window = new NativeWindow("Darkshot.Overlay", options, HandleMessage);

        var dpi = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 14393) ? PInvoke.GetDpiForWindow(_window.Handle) : 96u;
        _metrics = OverlayMetrics.ForDpi(dpi, loupeZoom, loupeSize, showLoupe);
        _crosshair = Crosshair.Create(dpi);
        _renderer = new OverlayRenderer(capture, _metrics, dpi);
        _state = new OverlayState(new Rectangle(Point.Empty, capture.ScreenBounds.Size), _metrics.HandleGrab);
        _session = new OverlaySession(_state, new AnnotationEditor(style ?? new AnnotationStyle(), _text.Render), _metrics, MonitorAt);

        System.Drawing.Point cursor;
        PInvoke.GetCursorPos(&cursor);
        _state.MouseMove(ToClient(cursor));
        _frame = BuildFrame();
    }

    public HWND Handle => _window.Handle;

    public Rectangle ScreenBounds => _capture.ScreenBounds;

    internal OverlayState State => _state;

    internal OverlaySession Session => _session;

    public void Show()
    {
        PInvoke.ShowWindow(_window.Handle, SHOW_WINDOW_CMD.SW_SHOW);
        PInvoke.SetForegroundWindow(_window.Handle);
        PInvoke.UpdateWindow(_window.Handle);
    }

    // Screen coordinates, like the capture bounds.
    public void Preselect(Rectangle screenArea)
    {
        _state.Select(new Rectangle(ToClient(screenArea.Location), screenArea.Size));
        _frame = BuildFrame();
    }

    // Back to editing, e.g. after the Save dialog was cancelled.
    public void Resume()
    {
        _finished = false;
        Show();
    }

    // The selected pixels with the annotations flattened onto them.
    public RasterImage Crop(Rectangle area)
    {
        var image = RasterImage.Crop(_capture.OriginalPixels(), _capture.ScreenBounds.Width, area);
        var under = _session.Editor.Shapes.Any(s => s.Tool == Tool.Eraser) ? (uint[])image.Pixels.Clone() : [];
        var canvas = new Canvas(image.Pixels, image.Width, image.Height, image.Width, area.Location, area, under);
        foreach (var shape in _session.Editor.Shapes)
        {
            Rasterizer.Draw(canvas, shape);
        }

        return image;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _window.Dispose();
        _renderer.Dispose();
        _text.Dispose();
        _capture.Dispose();
        PInvoke.DestroyCursor(_crosshair);
        PInvoke.BufferedPaintUnInit();
    }

    private static Point PointFrom(LPARAM lParam) => new((short)(lParam.Value & 0xFFFF), (short)((lParam.Value >> 16) & 0xFFFF));

    private static bool Pressed(ushort key) => PInvoke.GetKeyState(key) < 0;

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
                var cursor = CursorAt(_state.Cursor);
                PInvoke.SetCursor(cursor.Value == PInvoke.IDC_CROSS.Value && !_crosshair.IsNull ? _crosshair : PInvoke.LoadCursor(HINSTANCE.Null, cursor));
                return 1;
            case PInvoke.WM_LBUTTONDOWN:
                PInvoke.SetCapture(_window.Handle);
                Apply(_session.MouseDown(PointFrom(lParam)));
                return 0;
            case PInvoke.WM_MOUSEMOVE:
                Apply(_session.MouseMove(PointFrom(lParam), Pressed(VkShift)));
                return 0;
            case PInvoke.WM_LBUTTONUP:
                PInvoke.ReleaseCapture();
                Apply(_session.MouseUp(PointFrom(lParam), Pressed(VkShift)));
                return 0;
            case PInvoke.WM_LBUTTONDBLCLK:
                Apply(_session.DoubleClick(PointFrom(lParam)));
                return 0;
            case PInvoke.WM_RBUTTONUP:
                Apply(_session.RightClick());
                return 0;
            case PInvoke.WM_MOUSEWHEEL:
                Apply(_session.Wheel((short)((wParam.Value >> 16) & 0xFFFF) / WheelDelta));
                PInvoke.SetTimer(_window.Handle, WidthReadoutTimer, WidthReadoutMs, null);
                return 0;
            case PInvoke.WM_TIMER when wParam.Value == HoldTimer:
                PInvoke.KillTimer(_window.Handle, HoldTimer);
                Apply(_session.HoldElapsed());
                return 0;
            case PInvoke.WM_TIMER when wParam.Value == WidthReadoutTimer:
                PInvoke.KillTimer(_window.Handle, WidthReadoutTimer);
                _session.HideWidthReadout();
                Refresh();
                return 0;
            case PInvoke.WM_KEYDOWN when Keys.TryGetValue((ushort)wParam.Value, out var key):
                Apply(_session.KeyDown(key, Pressed(VkShift), Pressed(VkControl)));
                return 0;
            case PInvoke.WM_CHAR:
                Apply(_session.Char((char)wParam.Value));
                return 0;
            case PInvoke.WM_DISPLAYCHANGE:
                // The frozen frame no longer matches the monitor layout.
                Finish(OverlayAction.Close);
                return 0;
            default:
                return null;
        }
    }

    private void Apply(SessionResult result)
    {
        if (result.Dirty is { } dirty)
        {
            Invalidate(dirty);
        }

        if (result.StartHold)
        {
            PInvoke.SetTimer(_window.Handle, HoldTimer, HoldMs, null);
        }

        if (result.PickColor)
        {
            PInvoke.ReleaseCapture(); // the modal dialog gets the button-up
            if (_colors.Pick(_window.Handle, _session.Editor.Style.Color) is { } color)
            {
                Apply(_session.SetColor(color));
            }
        }

        Finish(result.Action);
        Refresh();
        if (result.Action == OverlayAction.None)
        {
            // WM_PAINT waits until no input is queued, so during a fast drag the picture would trail the mouse.
            PInvoke.UpdateWindow(_window.Handle);
        }
    }

    private PCWSTR CursorAt(Point point)
    {
        if (_session.OnChrome(point))
        {
            return PInvoke.IDC_ARROW;
        }

        var editor = _session.Editor;
        if (editor.IsDraggingText || editor.HitText(point) != TextHit.None)
        {
            return editor.HitText(point) == TextHit.Inside && !editor.IsDraggingText ? PInvoke.IDC_IBEAM : PInvoke.IDC_SIZEALL;
        }

        if (_session.IsDrawingArea(point) || _session.Editor.IsDrawing)
        {
            return _session.Editor.Tool == Tool.Text ? PInvoke.IDC_IBEAM : PInvoke.IDC_CROSS;
        }

        if (_state.Mode == OverlayMode.Moving)
        {
            return PInvoke.IDC_SIZEALL;
        }

        return _state.HandleAt(point) switch
        {
            SelectionHandle.Inside or SelectionHandle.Border => PInvoke.IDC_SIZEALL,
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
            Invalidate(area);
        }

        _frame = next;
    }

    private void Invalidate(Rectangle area)
    {
        var rect = new RECT { left = area.Left, top = area.Top, right = area.Right, bottom = area.Bottom };
        PInvoke.InvalidateRect(_window.Handle, &rect, false);
    }

    private OverlayFrame BuildFrame() => OverlayFrame.Build(_session, _metrics, _renderer.MeasureLabel, MonitorAt);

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
        var region = PInvoke.CreateRectRgn(0, 0, 0, 0);
        var parts = (int)PInvoke.GetUpdateRgn(_window.Handle, region, false) == ComplexRegion ? RegionRects(region) : null;
        PInvoke.DeleteObject(new HGDIOBJ(region.Value));

        PAINTSTRUCT paint;
        var dc = PInvoke.BeginPaint(_window.Handle, &paint);
        var bounds = Rectangle.FromLTRB(paint.rcPaint.left, paint.rcPaint.top, paint.rcPaint.right, paint.rcPaint.bottom);
        PaintAreas(dc, bounds, parts ?? [bounds]);

        PInvoke.EndPaint(_window.Handle, &paint);
    }

    // The update region's own rectangles: a moved selection's old and new strips are far apart, and painting their
    // bounding box would repaint the whole selection. Too many pieces cost more than the box.
    private static Rectangle[]? RegionRects(HRGN region)
    {
        var size = PInvoke.GetRegionData(region, 0, null);
        if (size is 0 or > MaxRegionBytes)
        {
            return null;
        }

        var data = stackalloc byte[MaxRegionBytes];
        if (PInvoke.GetRegionData(region, size, (RGNDATA*)data) == 0)
        {
            return null;
        }

        var header = (RGNDATAHEADER*)data;
        var rects = (RECT*)(data + header->dwSize);
        var result = new Rectangle[header->nCount];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = Rectangle.FromLTRB(rects[i].left, rects[i].top, rects[i].right, rects[i].bottom);
        }

        return result;
    }

    // All pieces go into one buffer that reaches the screen in a single blit (clipped to the update region by BeginPaint):
    // blitting piece by piece let the screen refresh in between, so a shape crossing several pieces flickered.
    private void PaintAreas(HDC dc, Rectangle bounds, Rectangle[] clips)
    {
        var target = new RECT { left = bounds.Left, top = bounds.Top, right = bounds.Right, bottom = bounds.Bottom };
        HDC buffer;
        // Top-down DIB so the rasterizer can write the buffer's pixels directly.
        var bufferedPaint = PInvoke.BeginBufferedPaint(dc, &target, BP_BUFFERFORMAT.BPBF_TOPDOWNDIB, null, &buffer);
        if (bufferedPaint == 0)
        {
            foreach (var clip in clips)
            {
                _renderer.Paint(dc, [], 0, clip, _session, _frame); // no buffer available: draw directly rather than not at all
            }

            return;
        }

        RGBQUAD* bits;
        int stride;
        var hasBits = PInvoke.GetBufferedPaintBits(bufferedPaint, &bits, &stride).Succeeded;
        foreach (var clip in clips)
        {
            var pixels = hasBits
                ? new Span<uint>((uint*)bits + ((clip.Y - bounds.Y) * stride) + (clip.X - bounds.X), ((clip.Height - 1) * stride) + clip.Width)
                : [];

            // Chrome drawn for one piece must not spill over pieces already painted.
            var saved = PInvoke.SaveDC(buffer);
            PInvoke.IntersectClipRect(buffer, clip.Left, clip.Top, clip.Right, clip.Bottom);
            _renderer.Paint(buffer, pixels, stride, clip, _session, _frame);
            PInvoke.RestoreDC(buffer, saved);
        }

        PInvoke.EndBufferedPaint(bufferedPaint, true);
    }
}