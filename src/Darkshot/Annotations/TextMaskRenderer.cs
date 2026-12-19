using Darkshot.Native;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Darkshot.Annotations;

// GDI draws white text on black into a scratch DIB; its green channel is the anti-aliased coverage.
internal sealed unsafe class TextMaskRenderer : IDisposable
{
    private const uint White = 0x00FFFFFF;
    private const DRAW_TEXT_FORMAT Format = DRAW_TEXT_FORMAT.DT_SINGLELINE | DRAW_TEXT_FORMAT.DT_NOPREFIX | DRAW_TEXT_FORMAT.DT_NOCLIP;

    private readonly Dictionary<int, HFONT> _fonts = [];
    private readonly HDC _measureDc = PInvoke.CreateCompatibleDC(HDC.Null);
    private bool _disposed;

    public TextMask Render(string text, int height)
    {
        var font = new HGDIOBJ(FontFor(height).Value);
        var previous = PInvoke.SelectObject(_measureDc, font);
        // Measure a tall glyph pair so the line height (and caret) is the same with or without text.
        var line = Measure("Ag");
        var width = text.Length == 0 ? 0 : Measure(text).Width;
        var advances = Advances(text);
        PInvoke.SelectObject(_measureDc, previous);
        if (width == 0)
        {
            return new TextMask(0, line.Height, [], advances);
        }

        using var surface = new DibSurface(new Size(width, line.Height));
        var previousFont = PInvoke.SelectObject(surface.Dc, font);
        PInvoke.SetBkMode(surface.Dc, BACKGROUND_MODE.TRANSPARENT);
        PInvoke.SetTextColor(surface.Dc, new COLORREF(White));
        var rect = new RECT { right = width, bottom = line.Height };
        fixed (char* chars = text)
        {
            _ = PInvoke.DrawText(surface.Dc, chars, text.Length, &rect, Format);
        }

        PInvoke.GdiFlush();
        PInvoke.SelectObject(surface.Dc, previousFont);

        var pixels = surface.Pixels();
        var coverage = new byte[pixels.Length];
        for (var i = 0; i < pixels.Length; i++)
        {
            coverage[i] = (byte)(pixels[i] >> 8);
        }

        return new TextMask(width, line.Height, coverage, advances);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        PInvoke.DeleteDC(_measureDc);
        foreach (var font in _fonts.Values)
        {
            PInvoke.DeleteObject(new HGDIOBJ(font.Value));
        }
    }

    private Size Measure(string text)
    {
        var rect = default(RECT);
        fixed (char* chars = text)
        {
            _ = PInvoke.DrawText(_measureDc, chars, text.Length, &rect, Format | DRAW_TEXT_FORMAT.DT_CALCRECT);
        }

        return new Size(rect.right - rect.left, rect.bottom - rect.top);
    }

    private int[] Advances(string text)
    {
        var advances = new int[text.Length];
        if (text.Length == 0)
        {
            return advances;
        }

        SIZE size;
        fixed (char* chars = text)
        fixed (int* dx = advances)
        {
            PInvoke.GetTextExtentExPoint(_measureDc, chars, text.Length, 0, null, dx, &size);
        }

        return advances;
    }

    private HFONT FontFor(int height)
    {
        if (!_fonts.TryGetValue(height, out var font))
        {
            fixed (char* face = "Segoe UI")
            {
                // Grayscale anti-aliasing: ClearType's colour fringes would end up baked into the screenshot.
                font = PInvoke.CreateFont(-height, 0, 0, 0, 600, 0, 0, 0, FONT_CHARSET.DEFAULT_CHARSET, FONT_OUTPUT_PRECISION.OUT_DEFAULT_PRECIS,
                    FONT_CLIP_PRECISION.CLIP_DEFAULT_PRECIS, FONT_QUALITY.ANTIALIASED_QUALITY, 0, face);
            }

            _fonts[height] = font;
        }

        return font;
    }
}