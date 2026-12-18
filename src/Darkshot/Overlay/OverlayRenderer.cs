using System.Drawing;
using Darkshot.Capture;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Darkshot.Overlay;

// GDI drawing of one overlay frame into a (buffered) paint DC. GDI objects are created once per overlay.
internal sealed unsafe class OverlayRenderer : IDisposable
{
    // COLORREF is 0x00BBGGRR.
    private const uint Accent = 0x00F65C8B;    // #8B5CF6
    private const uint Panel = 0x00241E1E;     // #1E1E24
    private const uint Text = 0x00EBE6E6;      // #E6E6EB
    private const uint Grid = 0x00403838;      // subtle grid on the loupe

    private readonly CapturedScreen _capture;
    private readonly OverlayMetrics _metrics;
    private readonly HBRUSH _accent;
    private readonly HBRUSH _panel;
    private readonly HBRUSH _grid;
    private readonly HFONT _font;
    private readonly HDC _measureDc;
    private readonly HGDIOBJ _measurePreviousFont;
    private bool _disposed;

    public OverlayRenderer(CapturedScreen capture, OverlayMetrics metrics, uint dpi)
    {
        _capture = capture;
        _metrics = metrics;
        _accent = PInvoke.CreateSolidBrush(new COLORREF(Accent));
        _panel = PInvoke.CreateSolidBrush(new COLORREF(Panel));
        _grid = PInvoke.CreateSolidBrush(new COLORREF(Grid));
        fixed (char* face = "Segoe UI")
        {
            _font = PInvoke.CreateFont(-(int)Math.Round(12 * dpi / 96.0), 0, 0, 0, 400, 0, 0, 0, FONT_CHARSET.DEFAULT_CHARSET,
                FONT_OUTPUT_PRECISION.OUT_DEFAULT_PRECIS, FONT_CLIP_PRECISION.CLIP_DEFAULT_PRECIS, FONT_QUALITY.ANTIALIASED_QUALITY,
                0, face);
        }

        _measureDc = PInvoke.CreateCompatibleDC(HDC.Null);
        _measurePreviousFont = PInvoke.SelectObject(_measureDc, new HGDIOBJ(_font.Value));
    }

    public Size MeasureLabel(string text)
    {
        var rect = default(RECT);
        fixed (char* chars = text)
        {
            PInvoke.DrawText(_measureDc, chars, text.Length, &rect, DRAW_TEXT_FORMAT.DT_CALCRECT | DRAW_TEXT_FORMAT.DT_SINGLELINE);
        }

        var padding = _metrics.Gap;
        return new Size(rect.right - rect.left + (padding * 2), rect.bottom - rect.top + padding);
    }

    public void Paint(HDC dc, Rectangle clip, OverlayState state, OverlayFrame frame)
    {
        PInvoke.BitBlt(dc, clip.X, clip.Y, clip.Width, clip.Height, _capture.DimmedDc, clip.X, clip.Y, ROP_CODE.SRCCOPY);

        if (frame.Selection is { } selection)
        {
            var visible = Rectangle.Intersect(selection, clip);
            if (!visible.IsEmpty)
            {
                PInvoke.BitBlt(dc, visible.X, visible.Y, visible.Width, visible.Height, _capture.OriginalDc, visible.X, visible.Y, ROP_CODE.SRCCOPY);
            }

            Frame(dc, Rectangle.Inflate(selection, 1, 1), _accent);
            if (state.Mode != OverlayMode.Creating)
            {
                PaintHandles(dc, selection);
            }
        }

        if (frame is { Label: { } label, LabelText: { } text })
        {
            Fill(dc, label, _panel);
            DrawText(dc, label, text, DRAW_TEXT_FORMAT.DT_CENTER | DRAW_TEXT_FORMAT.DT_VCENTER | DRAW_TEXT_FORMAT.DT_SINGLELINE);
        }

        if (frame.Loupe is { } loupe)
        {
            PaintLoupe(dc, loupe, state.Cursor);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        PInvoke.SelectObject(_measureDc, _measurePreviousFont);
        PInvoke.DeleteDC(_measureDc);
        PInvoke.DeleteObject(new HGDIOBJ(_font.Value));
        PInvoke.DeleteObject(new HGDIOBJ(_accent.Value));
        PInvoke.DeleteObject(new HGDIOBJ(_panel.Value));
        PInvoke.DeleteObject(new HGDIOBJ(_grid.Value));
    }

    private static RECT ToRect(Rectangle r) => new() { left = r.Left, top = r.Top, right = r.Right, bottom = r.Bottom };

    private static void Fill(HDC dc, Rectangle area, HBRUSH brush)
    {
        var rect = ToRect(area);
        PInvoke.FillRect(dc, &rect, brush);
    }

    private static void Frame(HDC dc, Rectangle area, HBRUSH brush)
    {
        var rect = ToRect(area);
        PInvoke.FrameRect(dc, &rect, brush);
    }

    private void PaintHandles(HDC dc, Rectangle selection)
    {
        var size = _metrics.HandleSize;
        foreach (var handle in SelectionGeometry.ResizeHandles)
        {
            var center = SelectionGeometry.HandleCenter(selection, handle);
            var box = new Rectangle(center.X - (size / 2), center.Y - (size / 2), size, size);
            Fill(dc, box, _accent);
            Frame(dc, box, _panel);
        }
    }

    private void PaintLoupe(HDC dc, Rectangle loupe, Point cursor)
    {
        var zoom = _metrics.LoupeZoom;
        var cells = _metrics.LoupeCells;
        var side = _metrics.LoupeSide;
        var view = new Rectangle(loupe.X, loupe.Y, side, side);

        // Nearest-neighbour so each source pixel is a crisp zoom×zoom block.
        PInvoke.SetStretchBltMode(dc, STRETCH_BLT_MODE.COLORONCOLOR);
        PInvoke.StretchBlt(dc, view.X, view.Y, side, side, _capture.OriginalDc, cursor.X - (cells / 2), cursor.Y - (cells / 2), cells, cells, ROP_CODE.SRCCOPY);

        for (var i = 1; i < cells; i++)
        {
            Fill(dc, new Rectangle(view.X + (i * zoom), view.Y, 1, side), _grid);
            Fill(dc, new Rectangle(view.X, view.Y + (i * zoom), side, 1), _grid);
        }

        Frame(dc, new Rectangle(view.X + ((cells / 2) * zoom), view.Y + ((cells / 2) * zoom), zoom + 1, zoom + 1), _accent);
        Frame(dc, view, _accent);

        var info = new Rectangle(loupe.X, loupe.Y + side, side, loupe.Height - side);
        Fill(dc, info, _panel);
        var pixel = _capture.PixelAt(cursor);
        var screen = new Point(cursor.X + _capture.ScreenBounds.X, cursor.Y + _capture.ScreenBounds.Y);
        DrawText(dc, info, LoupeText.Describe(screen, pixel), DRAW_TEXT_FORMAT.DT_CENTER | DRAW_TEXT_FORMAT.DT_VCENTER);
    }

    private void DrawText(HDC dc, Rectangle area, string text, DRAW_TEXT_FORMAT format)
    {
        var previousFont = PInvoke.SelectObject(dc, new HGDIOBJ(_font.Value));
        PInvoke.SetBkMode(dc, BACKGROUND_MODE.TRANSPARENT);
        PInvoke.SetTextColor(dc, new COLORREF(Text));

        // DT_VCENTER only works for single lines; centre multi-line text by measuring it first.
        var rect = ToRect(area);
        fixed (char* chars = text)
        {
            if (!format.HasFlag(DRAW_TEXT_FORMAT.DT_SINGLELINE))
            {
                var measured = rect;
                PInvoke.DrawText(dc, chars, text.Length, &measured, format | DRAW_TEXT_FORMAT.DT_CALCRECT);
                var offset = (area.Height - (measured.bottom - measured.top)) / 2;
                rect.top += offset;
            }

            PInvoke.DrawText(dc, chars, text.Length, &rect, format);
        }

        PInvoke.SelectObject(dc, previousFont);
    }
}