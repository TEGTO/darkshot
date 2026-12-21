using Darkshot.Annotations;
using Darkshot.Capture;
using System.Buffers;
using System.Drawing;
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
    private const uint Active = 0x00503A3B;    // #3B3A50, selected tool
    private const uint Hover = 0x0036302E;     // #2E3036
    private const uint AccentRgb = 0x8B5CF6;   // rasterizer colours are 0xRRGGBB
    private const uint MarkRgb = 0x8A8A96;     // the group corner mark: visible, quieter than the icon
    private const float SelectionOpacity = 0.45f;
    private const uint IconRgb = 0xE6E6EB;

    private readonly CapturedScreen _capture;
    private readonly OverlayMetrics _metrics;
    private readonly HBRUSH _accent;
    private readonly HBRUSH _panel;
    private readonly HPEN _brushOutline;
    private readonly HPEN _brushRing;
    private readonly HBRUSH _grid;
    private readonly HBRUSH _active;
    private readonly HBRUSH _hover;
    private readonly HBRUSH _icon;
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
        _brushOutline = PInvoke.CreatePen(PEN_STYLE.PS_SOLID, 1, new COLORREF(Panel));
        _brushRing = PInvoke.CreatePen(PEN_STYLE.PS_SOLID, 1, new COLORREF(0x00FFFFFF));
        _grid = PInvoke.CreateSolidBrush(new COLORREF(Grid));
        _active = PInvoke.CreateSolidBrush(new COLORREF(Active));
        _hover = PInvoke.CreateSolidBrush(new COLORREF(Hover));
        _icon = PInvoke.CreateSolidBrush(new COLORREF(Text));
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
            _ = PInvoke.DrawText(_measureDc, chars, text.Length, &rect, DRAW_TEXT_FORMAT.DT_CALCRECT | DRAW_TEXT_FORMAT.DT_SINGLELINE);
        }

        var padding = _metrics.Gap;
        return new Size(rect.right - rect.left + (padding * 2), rect.bottom - rect.top + padding);
    }

    // Bits are the paint buffer's pixels (top-down, Stride apart, pixel 0 at clip's top-left); empty when painting
    // straight to the window, in which case annotations and icons are skipped rather than drawn wrong.
    public void Paint(HDC dc, Span<uint> bits, int stride, Rectangle clip, OverlaySession session, OverlayFrame frame)
    {
        var state = session.State;
        PInvoke.BitBlt(dc, clip.X, clip.Y, clip.Width, clip.Height, _capture.DimmedDc, clip.X, clip.Y, ROP_CODE.SRCCOPY);

        if (frame.Selection is { } selection && Rectangle.Intersect(selection, clip) is { IsEmpty: false } visible)
        {
            PInvoke.BitBlt(dc, visible.X, visible.Y, visible.Width, visible.Height, _capture.OriginalDc, visible.X, visible.Y, ROP_CODE.SRCCOPY);
        }

        // Over the dim too, as in Lightshot: what is drawn stays visible; only the part inside the selection is copied.
        if (!bits.IsEmpty && session.Editor.All.Any())
        {
            PInvoke.GdiFlush(); // the blits must land before the rasterizer writes over them
            var under = session.Editor.All.Any(s => s.Tool == Tool.Eraser) ? ArrayPool<uint>.Shared.Rent(bits.Length) : null;
            try
            {
                if (under is not null)
                {
                    bits.CopyTo(under);
                }

                var canvas = new Canvas(bits, clip.Width, clip.Height, stride, clip.Location, clip, under.AsSpan(0, under is null ? 0 : bits.Length));
                foreach (var shape in session.Editor.All)
                {
                    // Under the text, so the selected letters stay readable.
                    if (ReferenceEquals(shape, session.Editor.Current) && session.Editor.Highlight is { } highlight)
                    {
                        Rasterizer.Fill(canvas, highlight, AccentRgb, SelectionOpacity);
                    }

                    Rasterizer.Draw(canvas, shape);
                }
            }
            finally
            {
                if (under is not null)
                {
                    ArrayPool<uint>.Shared.Return(under);
                }
            }
        }

        if (frame.Selection is { } framed)
        {
            PaintBorder(dc, framed, clip);
            if (state.Mode != OverlayMode.Creating)
            {
                PaintHandles(dc, framed);
            }

            if (session.Editor.TextBox is { } box)
            {
                Frame(dc, box, _accent);
            }

            if (session.Editor.Caret is { } caret)
            {
                Fill(dc, caret, _accent);
            }
        }

        if (frame.Brush is { } brush)
        {
            PaintBrush(dc, brush);
        }

        if (frame is { Label: { } label, LabelText: { } text } && clip.IntersectsWith(label))
        {
            Fill(dc, label, _panel);
            DrawText(dc, label, text, DRAW_TEXT_FORMAT.DT_CENTER | DRAW_TEXT_FORMAT.DT_VCENTER | DRAW_TEXT_FORMAT.DT_SINGLELINE);
        }

        if (frame.Toolbars is { } toolbars && (clip.IntersectsWith(toolbars.Vertical) || clip.IntersectsWith(toolbars.Horizontal) || frame.FlyoutArea?.IntersectsWith(clip) == true))
        {
            PaintToolbars(dc, bits, stride, clip, frame, toolbars);
        }

        if (frame is { Tooltip: { } tooltip, TooltipText: { } tip } && clip.IntersectsWith(tooltip))
        {
            Fill(dc, tooltip, _panel);
            DrawText(dc, tooltip, tip, DRAW_TEXT_FORMAT.DT_CENTER | DRAW_TEXT_FORMAT.DT_VCENTER | DRAW_TEXT_FORMAT.DT_SINGLELINE);
        }

        if (frame.Loupe is { } loupe && clip.IntersectsWith(loupe))
        {
            PaintLoupe(dc, loupe, state.Cursor);
        }
    }

    private void PaintToolbars(HDC dc, Span<uint> bits, int stride, Rectangle clip, OverlayFrame frame, Toolbars toolbars)
    {
        Fill(dc, toolbars.Vertical, _panel);
        Fill(dc, toolbars.Horizontal, _panel);
        var flyout = Flyout(frame);
        if (flyout is { } row)
        {
            Fill(dc, row.Area, _panel);
            foreach (var (tool, cell) in row.Cells)
            {
                if (tool == frame.ActiveTool)
                {
                    Fill(dc, cell, _active);
                }
                else if (tool == frame.FlyoutHovered)
                {
                    Fill(dc, cell, _hover);
                }
            }
        }

        foreach (var (button, area) in toolbars.Buttons())
        {
            if (ShownTool(frame, button) is { } tool && tool == frame.ActiveTool)
            {
                Fill(dc, area, _active);
            }
            else if (button == frame.Hovered || button == frame.Flyout)
            {
                Fill(dc, area, _hover);
            }

            if (button == ToolbarButton.Color)
            {
                var inset = area.Width * 3 / 10;
                var swatch = Rectangle.Inflate(area, -inset, -inset);
                var brush = PInvoke.CreateSolidBrush(ColorPicker.ToColorRef(frame.Color));
                Fill(dc, swatch, brush);
                PInvoke.DeleteObject(new HGDIOBJ(brush.Value));
                Frame(dc, swatch, _icon);
            }
        }

        if (bits.IsEmpty)
        {
            return;
        }

        PInvoke.GdiFlush();
        var canvas = new Canvas(bits, clip.Width, clip.Height, stride, clip.Location, clip);
        foreach (var (button, area) in toolbars.Buttons())
        {
            var shown = ShownTool(frame, button);
            var color = shown is { } tool && tool == frame.ActiveTool ? AccentRgb : IconRgb;
            var glyphs = shown is { } icon ? ToolbarIcons.For(icon, area, color) : ToolbarIcons.For(button, area, color);
            foreach (var glyph in glyphs)
            {
                Rasterizer.Draw(canvas, glyph);
            }

            if (Toolbars.IsGroup(button))
            {
                Rasterizer.Draw(canvas, ToolbarIcons.GroupMark(area, MarkRgb));
            }
        }

        foreach (var (tool, cell) in flyout?.Cells ?? [])
        {
            foreach (var glyph in ToolbarIcons.For(tool, cell, tool == frame.ActiveTool ? AccentRgb : IconRgb))
            {
                Rasterizer.Draw(canvas, glyph);
            }
        }
    }

    // The tool a tool button stands for right now; null for action buttons.
    private static Tool? ShownTool(OverlayFrame frame, ToolbarButton button) => button switch
    {
        ToolbarButton.Freehand => frame.Shown.Freehand,
        ToolbarButton.Lines => frame.Shown.Lines,
        ToolbarButton.Shapes => frame.Shown.Shapes,
        _ => Toolbars.ToolsOf(button) is [var only] ? only : null,
    };

    private (Rectangle Area, (Tool Tool, Rectangle Cell)[] Cells)? Flyout(OverlayFrame frame)
    {
        if (frame is not { Flyout: { } group, FlyoutArea: { } area })
        {
            return null;
        }

        var size = _metrics.ButtonSize;
        return (area, [.. Toolbars.ToolsOf(group).Select((tool, i) => (tool, new Rectangle(area.X + (i * size), area.Y, size, size)))]);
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
        PInvoke.DeleteObject(new HGDIOBJ(_brushOutline.Value));
        PInvoke.DeleteObject(new HGDIOBJ(_brushRing.Value));
        PInvoke.DeleteObject(new HGDIOBJ(_grid.Value));
        PInvoke.DeleteObject(new HGDIOBJ(_active.Value));
        PInvoke.DeleteObject(new HGDIOBJ(_hover.Value));
        PInvoke.DeleteObject(new HGDIOBJ(_icon.Value));
    }

    private static RECT ToRect(Rectangle r) => new() { left = r.Left, top = r.Top, right = r.Right, bottom = r.Bottom };

    private static void Fill(HDC dc, Rectangle area, HBRUSH brush)
    {
        var rect = ToRect(area);
        _ = PInvoke.FillRect(dc, &rect, brush);
    }

    private static void Frame(HDC dc, Rectangle area, HBRUSH brush)
    {
        var rect = ToRect(area);
        _ = PInvoke.FrameRect(dc, &rect, brush);
    }

    // Violet dashes on a dark track: readable on light and dark screens alike.
    private void PaintBorder(HDC dc, Rectangle selection, Rectangle clip)
    {
        var width = _metrics.Border;
        var outer = Rectangle.Inflate(selection, width, width);
        Fill(dc, outer with { Height = width }, _panel);
        Fill(dc, outer with { Y = outer.Bottom - width, Height = width }, _panel);
        Fill(dc, outer with { Width = width }, _panel);
        Fill(dc, outer with { X = outer.Right - width, Width = width }, _panel);
        // Each paint covers a small piece; filling every dash of a big selection, clipped away or not, cost milliseconds.
        foreach (var dash in OverlayLayout.BorderDashes(selection, _metrics).Where(clip.IntersectsWith))
        {
            Fill(dc, dash, _accent);
        }
    }

    // White ring with a dark outline, like the crosshair, so it shows on any background.
    private void PaintBrush(HDC dc, Rectangle area)
    {
        // The outline only runs outside the ring: inside, it would hide most of a thin stroke's opening.
        var ring = Rectangle.Inflate(area, -2, -2);
        var outline = Rectangle.Inflate(area, -1, -1);
        var previousBrush = PInvoke.SelectObject(dc, PInvoke.GetStockObject(GET_STOCK_OBJECT_FLAGS.NULL_BRUSH));
        var previousPen = PInvoke.SelectObject(dc, new HGDIOBJ(_brushOutline.Value));
        PInvoke.Ellipse(dc, outline.Left, outline.Top, outline.Right, outline.Bottom);
        PInvoke.SelectObject(dc, new HGDIOBJ(_brushRing.Value));
        PInvoke.Ellipse(dc, ring.Left, ring.Top, ring.Right, ring.Bottom);
        PInvoke.SelectObject(dc, previousPen);
        PInvoke.SelectObject(dc, previousBrush);
    }

    private void PaintHandles(HDC dc, Rectangle selection)
    {
        var size = _metrics.HandleSize;
        foreach (var handle in SelectionGeometry.ResizeHandles)
        {
            var center = SelectionGeometry.HandleCenter(selection, handle);
            var box = new Rectangle(center.X - (size / 2), center.Y - (size / 2), size, size);
            // Hollow like Lightshot's: the screenshot shows through (not the border running under it), inside an accent
            // ring with a dark outline so it stands out on any background.
            var hole = Rectangle.Inflate(box, -2, -2);
            PInvoke.BitBlt(dc, hole.X, hole.Y, hole.Width, hole.Height, _capture.DimmedDc, hole.X, hole.Y, ROP_CODE.SRCCOPY);
            if (Rectangle.Intersect(hole, selection) is { IsEmpty: false } lit)
            {
                PInvoke.BitBlt(dc, lit.X, lit.Y, lit.Width, lit.Height, _capture.OriginalDc, lit.X, lit.Y, ROP_CODE.SRCCOPY);
            }

            Frame(dc, box, _panel);
            Frame(dc, Rectangle.Inflate(box, -1, -1), _accent);
        }
    }

    private void PaintLoupe(HDC dc, Rectangle loupe, Point cursor)
    {
        var zoom = _metrics.LoupeZoom;
        var cells = _metrics.LoupeCells;
        var side = _metrics.LoupeSide;
        var view = new Rectangle(loupe.X, loupe.Y, side, side);

        // Nearest-neighbour so each source pixel is a crisp zoom×zoom block.
        _ = PInvoke.SetStretchBltMode(dc, STRETCH_BLT_MODE.COLORONCOLOR);
        PInvoke.StretchBlt(dc, view.X, view.Y, side, side, _capture.OriginalDc, cursor.X - (cells / 2), cursor.Y - (cells / 2), cells, cells, ROP_CODE.SRCCOPY);

        for (var i = 1; i < cells; i++)
        {
            Fill(dc, new Rectangle(view.X + (i * zoom), view.Y, 1, side), _grid);
            Fill(dc, new Rectangle(view.X, view.Y + (i * zoom), side, 1), _grid);
        }

        // The cursor's row and column in accent, so the eye finds its cell from the loupe's edges; the cell itself gets a
        // 2 px ring with a dark outline, since a lone 1 px violet line is lost on white.
        var cursorCell = new Rectangle(view.X + ((cells / 2) * zoom), view.Y + ((cells / 2) * zoom), zoom + 1, zoom + 1);
        foreach (var edge in new[] { cursorCell.Left, cursorCell.Right - 1 })
        {
            Fill(dc, new Rectangle(edge, view.Y, 1, side), _accent);
        }

        foreach (var edge in new[] { cursorCell.Top, cursorCell.Bottom - 1 })
        {
            Fill(dc, new Rectangle(view.X, edge, side, 1), _accent);
        }

        Frame(dc, Rectangle.Inflate(cursorCell, 2, 2), _panel);
        Frame(dc, Rectangle.Inflate(cursorCell, 1, 1), _accent);
        Frame(dc, cursorCell, _accent);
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
                _ = PInvoke.DrawText(dc, chars, text.Length, &measured, format | DRAW_TEXT_FORMAT.DT_CALCRECT);
                var offset = (area.Height - (measured.bottom - measured.top)) / 2;
                rect.top += offset;
            }

            _ = PInvoke.DrawText(dc, chars, text.Length, &rect, format);
        }

        PInvoke.SelectObject(dc, previousFont);
    }
}