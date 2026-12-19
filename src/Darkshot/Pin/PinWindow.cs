using Darkshot.Annotations;
using Darkshot.Native;
using Darkshot.Output;
using Darkshot.Overlay;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Darkshot.Pin;

internal enum PinAction
{
    Edit,
    Copy,
    Save,
    Close,
}

// Where things go inside a pin: a 1 px accent border around the image, the buttons in the image's top-right corner.
internal sealed record PinLayout(Size Image, int ButtonSize, int Margin)
{
    public const int Border = 1;

    public static readonly PinAction[] Actions = [PinAction.Edit, PinAction.Copy, PinAction.Save, PinAction.Close];

    public Size Window => new(Image.Width + (2 * Border), Image.Height + (2 * Border));

    public Rectangle Close => Buttons().First(b => b.Action == PinAction.Close).Area;

    // Everything the buttons cover, for repainting on hover.
    public Rectangle Strip => Buttons().Select(b => b.Area).Aggregate(Rectangle.Union);

    // The image keeps the exact screen position it was captured from; the border sits just outside it.
    public static Point WindowLocation(Point imageOnScreen) => new(imageOnScreen.X - Border, imageOnScreen.Y - Border);

    // Right to left from the corner; a pin too narrow for all of them drops buttons from the left, never the ×,
    // which is clamped so it stays fully inside even a tiny pin.
    public IEnumerable<(PinAction Action, Rectangle Area)> Buttons()
    {
        var top = Border + Math.Min(Margin, Math.Max(0, Image.Height - ButtonSize));
        var right = Window.Width - Border - Margin;
        for (var i = 0; i < Actions.Length; i++)
        {
            var x = right - ((i + 1) * ButtonSize);
            if (x < Border && i > 0)
            {
                yield break;
            }

            yield return (Actions[^(i + 1)], new Rectangle(Math.Max(Border, x), top, ButtonSize, ButtonSize));
        }
    }

    // Everything but the visible buttons is a caption, so Windows itself handles the drag.
    public PinAction? ButtonAt(Point client, bool hovered)
    {
        if (!hovered)
        {
            return null;
        }

        foreach (var (action, area) in Buttons())
        {
            if (area.Contains(client))
            {
                return action;
            }
        }

        return null;
    }
}

// A borderless, always-on-top copy of a capture at 1:1 physical pixels. Move it, or on hover: edit it again in the
// overlay, copy, save or close it (FR-P).
internal sealed unsafe class PinWindow : IDisposable
{
    private const uint Accent = 0x00F65C8B;  // COLORREF #8B5CF6
    private const uint PanelRgb = 0x1E1E24;
    private const uint HoverRgb = 0x2E3036; // as on the overlay toolbars
    private const uint IconRgb = 0xE6E6EB;
    private const ushort VkEscape = 0x1B;
    private const nint HitClient = 1;
    private const nint HitCaption = 2;

    private readonly NativeWindow _window;
    private readonly DibSurface _image;
    private readonly Dictionary<PinAction, DibSurface> _buttons;
    private readonly Dictionary<PinAction, DibSurface> _pointedButtons;
    private readonly HBRUSH _accent;
    private readonly PinLayout _layout;
    private readonly Action<PinWindow, PinAction> _onAction;
    private bool _hovered;
    private PinAction? _pointed;
    private bool _closed;
    private bool _disposed;

    // Close hides the pin first; the owner disposes it when told, outside this window procedure.
    public PinWindow(RasterImage image, Point imageOnScreen, Action<PinWindow, PinAction> onAction)
    {
        _onAction = onAction;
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
        _buttons = PinLayout.Actions.ToDictionary(a => a, a => RenderButton(a, _layout.ButtonSize, PanelRgb));
        _pointedButtons = PinLayout.Actions.ToDictionary(a => a, a => RenderButton(a, _layout.ButtonSize, HoverRgb));
        _accent = PInvoke.CreateSolidBrush(new COLORREF(Accent));
    }

    public HWND Handle => _window.Handle;

    internal bool Hovered => _hovered;

    // The button under the mouse, drawn lighter like a hovered toolbar button.
    internal PinAction? Pointed => _pointed;

    internal PinLayout Layout => _layout;

    // Where the image is now: the pin may have been dragged away from where it was captured.
    public Point ImageOnScreen
    {
        get
        {
            RECT window;
            PInvoke.GetWindowRect(_window.Handle, &window);
            return new Point(window.left + PinLayout.Border, window.top + PinLayout.Border);
        }
    }

    public RasterImage Snapshot() => RasterImage.Crop(_image.Pixels(), _layout.Image.Width, new Rectangle(Point.Empty, _layout.Image));

    public void Hide() => PInvoke.ShowWindow(_window.Handle, SHOW_WINDOW_CMD.SW_HIDE);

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
        foreach (var button in _buttons.Values.Concat(_pointedButtons.Values))
        {
            button.Dispose();
        }

        PInvoke.DeleteObject(new HGDIOBJ(_accent.Value));
    }

    private static DibSurface RenderButton(PinAction action, int size, uint background)
    {
        var area = new Rectangle(0, 0, size, size);
        var glyphs = action switch
        {
            PinAction.Edit => ToolbarIcons.For(Tool.Pen, area, IconRgb),
            PinAction.Copy => ToolbarIcons.For(ToolbarButton.Copy, area, IconRgb),
            PinAction.Save => ToolbarIcons.For(ToolbarButton.Save, area, IconRgb),
            _ => ToolbarIcons.For(ToolbarButton.Close, area, IconRgb),
        };
        var surface = new DibSurface(new Size(size, size));
        var pixels = surface.Pixels();
        pixels.Fill(background);
        var canvas = new Canvas(pixels, size, size, size, Point.Empty, area);
        foreach (var glyph in glyphs)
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
                return _layout.ButtonAt(ToClient(lParam), _hovered) is null ? HitCaption : HitClient;
            case PInvoke.WM_NCMOUSEMOVE:
                Hover(TRACKMOUSEEVENT_FLAGS.TME_LEAVE | TRACKMOUSEEVENT_FLAGS.TME_NONCLIENT);
                SetPointed(null); // over the image, which is caption: no button
                return 0;
            case PInvoke.WM_MOUSEMOVE:
                Hover(TRACKMOUSEEVENT_FLAGS.TME_LEAVE);
                SetPointed(_layout.ButtonAt(PointFrom(lParam), _hovered));
                return 0;
            case PInvoke.WM_NCMOUSELEAVE:
            case PInvoke.WM_MOUSELEAVE:
                // Moving between the caption area and a button fires a leave too; only a real exit hides the buttons.
                if (!CursorInside())
                {
                    SetPointed(null);
                    SetHovered(false);
                }

                return 0;
            case PInvoke.WM_LBUTTONUP when _layout.ButtonAt(PointFrom(lParam), _hovered) is { } action and not PinAction.Close:
                _onAction(this, action);
                return 0;
            case PInvoke.WM_LBUTTONUP when _layout.ButtonAt(PointFrom(lParam), _hovered) == PinAction.Close:
            case PInvoke.WM_NCLBUTTONDBLCLK:
            case PInvoke.WM_LBUTTONDBLCLK:
            case PInvoke.WM_KEYDOWN when (ushort)wParam.Value == VkEscape:
                Close();
                return 0;
            case PInvoke.WM_CONTEXTMENU:
                return 0; // no system menu on right-click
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
        var strip = _layout.Strip;
        var rect = new RECT { left = strip.Left, top = strip.Top, right = strip.Right, bottom = strip.Bottom };
        PInvoke.InvalidateRect(_window.Handle, &rect, false);
    }

    private void SetPointed(PinAction? action)
    {
        if (_pointed == action)
        {
            return;
        }

        _pointed = action;
        var strip = _layout.Strip;
        var rect = new RECT { left = strip.Left, top = strip.Top, right = strip.Right, bottom = strip.Bottom };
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
        _onAction(this, PinAction.Close);
    }

    private void Paint()
    {
        PAINTSTRUCT paint;
        var dc = PInvoke.BeginPaint(_window.Handle, &paint);
        var size = _layout.Window;
        PInvoke.BitBlt(dc, PinLayout.Border, PinLayout.Border, _layout.Image.Width, _layout.Image.Height, _image.Dc, 0, 0, ROP_CODE.SRCCOPY);
        var frame = new RECT { right = size.Width, bottom = size.Height };
        _ = PInvoke.FrameRect(dc, &frame, _accent);
        if (_hovered)
        {
            foreach (var (action, area) in _layout.Buttons())
            {
                PInvoke.BitBlt(dc, area.X, area.Y, area.Width, area.Height, (action == _pointed ? _pointedButtons : _buttons)[action].Dc, 0, 0, ROP_CODE.SRCCOPY);
            }
        }

        PInvoke.EndPaint(_window.Handle, &paint);
    }
}