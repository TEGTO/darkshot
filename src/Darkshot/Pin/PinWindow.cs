using System.Drawing;
using Darkshot.Annotations;
using Darkshot.Native;
using Darkshot.Output;
using Darkshot.Overlay;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Darkshot.Pin;

// Where things go inside a pin: a 1 px accent border around the image, the × in the image's top-right corner.
internal sealed record PinLayout(Size Image, int CloseSize, int CloseMargin)
{
    public const int Border = 1;

    public Size Window => new(Image.Width + (2 * Border), Image.Height + (2 * Border));

    // Clamped so a tiny pin still has its × fully inside.
    public Rectangle Close => new(
        Math.Max(Border, Window.Width - Border - CloseMargin - CloseSize),
        Border + Math.Min(CloseMargin, Math.Max(0, Image.Height - CloseSize)),
        CloseSize,
        CloseSize);

    // The image keeps the exact screen position it was captured from; the border sits just outside it.
    public static Point WindowLocation(Point imageOnScreen) => new(imageOnScreen.X - Border, imageOnScreen.Y - Border);

    // Everything but the visible × is a caption, so Windows itself handles the drag.
    public bool IsClose(Point client, bool hovered) => hovered && Close.Contains(client);
}

// A borderless, always-on-top copy of a capture at 1:1 physical pixels. Move, close, nothing else (FR-P).
internal sealed unsafe class PinWindow : IDisposable
{
    private const uint Accent = 0x00F65C8B;  // COLORREF #8B5CF6
    private const uint PanelRgb = 0x1E1E24;
    private const uint IconRgb = 0xE6E6EB;
    private const ushort VkEscape = 0x1B;
    private const nint HitClient = 1;
    private const nint HitCaption = 2;

    private readonly NativeWindow _window;
    private readonly DibSurface _image;
    private readonly DibSurface _closeButton;
    private readonly HBRUSH _accent;
    private readonly PinLayout _layout;
    private readonly Action<PinWindow> _onClosed;
    private bool _hovered;
    private bool _closed;
    private bool _disposed;

    public PinWindow(RasterImage image, Point imageOnScreen, Action<PinWindow> onClosed)
    {
        _onClosed = onClosed;
        _image = new DibSurface(new Size(image.Width, image.Height));
        image.Pixels.CopyTo(_image.Pixels());

        var location = PinLayout.WindowLocation(imageOnScreen);
        var options = new WindowOptions(
            WNDCLASS_STYLES.CS_DBLCLKS,
            WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW,
            WINDOW_STYLE.WS_POPUP,
            new Rectangle(location, new Size(image.Width + (2 * PinLayout.Border), image.Height + (2 * PinLayout.Border))));
        _window = new NativeWindow("Darkshot.Pin", options, HandleMessage);

        var dpi = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 14393) ? PInvoke.GetDpiForWindow(_window.Handle) : 96u;
        var metrics = OverlayMetrics.ForDpi(dpi);
        _layout = new PinLayout(new Size(image.Width, image.Height), metrics.ButtonSize * 3 / 4, metrics.Gap);
        _closeButton = RenderCloseButton(_layout.CloseSize);
        _accent = PInvoke.CreateSolidBrush(new COLORREF(Accent));
    }

    public HWND Handle => _window.Handle;

    internal bool Hovered => _hovered;

    internal PinLayout Layout => _layout;

    public void Show()
    {
        PInvoke.ShowWindow(_window.Handle, SHOW_WINDOW_CMD.SW_SHOW);
        PInvoke.SetForegroundWindow(_window.Handle); // so Esc works straight away
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _window.Dispose();
        _image.Dispose();
        _closeButton.Dispose();
        PInvoke.DeleteObject(new HGDIOBJ(_accent.Value));
    }

    private static DibSurface RenderCloseButton(int size)
    {
        var surface = new DibSurface(new Size(size, size));
        var pixels = surface.Pixels();
        pixels.Fill(PanelRgb);
        var canvas = new Canvas(pixels, size, size, size, Point.Empty, new Rectangle(0, 0, size, size));
        foreach (var glyph in ToolbarIcons.For(ToolbarButton.Close, new Rectangle(0, 0, size, size), IconRgb))
        {
            Rasterizer.Draw(canvas, glyph);
        }

        return surface;
    }

    private nint? HandleMessage(uint msg, WPARAM wParam, LPARAM lParam)
    {
        switch (msg)
        {
            case PInvoke.WM_PAINT:
                Paint();
                return 0;
            case PInvoke.WM_ERASEBKGND:
                return 1;
            case PInvoke.WM_NCHITTEST:
                return _layout.IsClose(ToClient(lParam), _hovered) ? HitClient : HitCaption;
            case PInvoke.WM_NCMOUSEMOVE:
                Hover(TRACKMOUSEEVENT_FLAGS.TME_LEAVE | TRACKMOUSEEVENT_FLAGS.TME_NONCLIENT);
                return 0;
            case PInvoke.WM_MOUSEMOVE:
                Hover(TRACKMOUSEEVENT_FLAGS.TME_LEAVE);
                return 0;
            case PInvoke.WM_NCMOUSELEAVE:
            case PInvoke.WM_MOUSELEAVE:
                // Moving between the caption area and the × fires a leave too; only a real exit hides the ×.
                if (!CursorInside())
                {
                    SetHovered(false);
                }

                return 0;
            case PInvoke.WM_LBUTTONUP when _layout.IsClose(PointFrom(lParam), _hovered):
            case PInvoke.WM_NCLBUTTONDBLCLK:
            case PInvoke.WM_LBUTTONDBLCLK:
            case PInvoke.WM_KEYDOWN when (ushort)wParam.Value == VkEscape:
                Close();
                return 0;
            case PInvoke.WM_CONTEXTMENU:
                return 0; // no system menu on right-click: move and close only
            case PInvoke.WM_DPICHANGED:
                return 0; // keep 1:1 physical pixels instead of the suggested rescale
            default:
                return null;
        }
    }

    private static Point PointFrom(LPARAM lParam) => new((short)(lParam.Value & 0xFFFF), (short)((lParam.Value >> 16) & 0xFFFF));

    private Point ToClient(LPARAM screen)
    {
        RECT window;
        PInvoke.GetWindowRect(_window.Handle, &window);
        var point = PointFrom(screen);
        return new Point(point.X - window.left, point.Y - window.top);
    }

    private bool CursorInside()
    {
        RECT window;
        Point cursor;
        PInvoke.GetWindowRect(_window.Handle, &window);
        PInvoke.GetCursorPos(&cursor);
        return Rectangle.FromLTRB(window.left, window.top, window.right, window.bottom).Contains(cursor);
    }

    private void Hover(TRACKMOUSEEVENT_FLAGS flags)
    {
        var track = new TRACKMOUSEEVENT { cbSize = (uint)sizeof(TRACKMOUSEEVENT), dwFlags = flags, hwndTrack = _window.Handle };
        PInvoke.TrackMouseEvent(&track);
        SetHovered(true);
    }

    private void SetHovered(bool hovered)
    {
        if (_hovered == hovered)
        {
            return;
        }

        _hovered = hovered;
        var close = _layout.Close;
        var rect = new RECT { left = close.Left, top = close.Top, right = close.Right, bottom = close.Bottom };
        PInvoke.InvalidateRect(_window.Handle, &rect, false);
    }

    // Hidden at once; disposed by the owner outside this window procedure.
    private void Close()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        PInvoke.ShowWindow(_window.Handle, SHOW_WINDOW_CMD.SW_HIDE);
        _onClosed(this);
    }

    private void Paint()
    {
        PAINTSTRUCT paint;
        var dc = PInvoke.BeginPaint(_window.Handle, &paint);
        var size = _layout.Window;
        PInvoke.BitBlt(dc, PinLayout.Border, PinLayout.Border, _layout.Image.Width, _layout.Image.Height, _image.Dc, 0, 0, ROP_CODE.SRCCOPY);
        var frame = new RECT { right = size.Width, bottom = size.Height };
        PInvoke.FrameRect(dc, &frame, _accent);
        if (_hovered)
        {
            var close = _layout.Close;
            PInvoke.BitBlt(dc, close.X, close.Y, close.Width, close.Height, _closeButton.Dc, 0, 0, ROP_CODE.SRCCOPY);
        }

        PInvoke.EndPaint(_window.Handle, &paint);
    }
}