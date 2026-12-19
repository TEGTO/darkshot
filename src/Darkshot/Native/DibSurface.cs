using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Darkshot.Native;

// A 32bpp top-down DIB section selected into its own memory DC: GDI draws into it, code reads the pixels directly.
internal sealed unsafe class DibSurface : IDisposable
{
    private readonly HBITMAP _bitmap;
    private readonly HGDIOBJ _previous;
    private readonly void* _bits;
    private readonly int _pixelCount;
    private bool _disposed;

    public DibSurface(Size size)
    {
        _pixelCount = size.Width * size.Height;
        var info = new BITMAPINFO
        {
            bmiHeader = new BITMAPINFOHEADER
            {
                biSize = (uint)sizeof(BITMAPINFOHEADER),
                biWidth = size.Width,
                biHeight = -size.Height, // negative = top-down rows, so pixel index = y * width + x
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0, // BI_RGB
            },
        };

        void* bits;
        _bitmap = PInvoke.CreateDIBSection(HDC.Null, &info, DIB_USAGE.DIB_RGB_COLORS, &bits, HANDLE.Null, 0);
        if (_bitmap.IsNull)
        {
            throw new InvalidOperationException($"CreateDIBSection failed for {size.Width}x{size.Height}.");
        }

        _bits = bits;
        Dc = PInvoke.CreateCompatibleDC(HDC.Null);
        _previous = PInvoke.SelectObject(Dc, new HGDIOBJ(_bitmap.Value));
    }

    public HDC Dc { get; }

    // The span points into GDI memory the GC doesn't track: after Dispose it would be a use-after-free.
    public Span<uint> Pixels()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return new(_bits, _pixelCount);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        PInvoke.SelectObject(Dc, _previous);
        PInvoke.DeleteDC(Dc);
        PInvoke.DeleteObject(new HGDIOBJ(_bitmap.Value));
    }
}