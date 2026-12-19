using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Darkshot.Native;
using Darkshot.Output;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Darkshot.Capture;

// The frozen frame: original pixels plus a pre-dimmed copy, both as 32bpp top-down DIB sections in memory DCs.
// Pre-dimming costs one extra frame of RAM while the overlay is open, but makes every repaint a plain BitBlt.
internal sealed unsafe class CapturedScreen : IDisposable
{
    private readonly DibSurface _original;
    private readonly DibSurface _dimmed;
    private bool _disposed;

    private CapturedScreen(Rectangle screenBounds)
    {
        ScreenBounds = screenBounds;
        _original = new DibSurface(screenBounds.Size);
        _dimmed = new DibSurface(screenBounds.Size);
    }

    // Virtual-screen coordinates of pixel (0,0); the overlay window sits exactly here.
    public Rectangle ScreenBounds { get; }

    public HDC OriginalDc => _original.Dc;

    public HDC DimmedDc => _dimmed.Dc;

    public static Rectangle VirtualScreen() => new(
        PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_XVIRTUALSCREEN),
        PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_YVIRTUALSCREEN),
        PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXVIRTUALSCREEN),
        PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYVIRTUALSCREEN));

    public static CapturedScreen Capture(Rectangle screenBounds, bool includeCursor = false)
    {
        var captured = new CapturedScreen(screenBounds);
        ScreenGrab.CopyScreen(captured._original.Dc, screenBounds, includeCursor);
        captured.RefreshDimmed();
        return captured;
    }

    // For tests: a blank frame without touching the real screen.
    public static CapturedScreen Blank(Rectangle screenBounds) => new(screenBounds);

    public Span<uint> OriginalPixels() => _original.Pixels();

    public void RefreshDimmed()
    {
        PInvoke.GdiFlush();
        Dimmer.Halve(_original.Pixels(), _dimmed.Pixels());
    }

    // Puts an image (a pin being edited again) back where it sits on screen, so the overlay shows it under the dim.
    public void Paste(RasterImage image, Point screenLocation)
    {
        var at = new Rectangle(screenLocation.X - ScreenBounds.X, screenLocation.Y - ScreenBounds.Y, image.Width, image.Height);
        var visible = Rectangle.Intersect(at, new Rectangle(Point.Empty, ScreenBounds.Size));
        var pixels = _original.Pixels();
        for (var y = visible.Top; y < visible.Bottom; y++)
        {
            image.Pixels.AsSpan(((y - at.Y) * image.Width) + (visible.X - at.X), visible.Width)
                .CopyTo(pixels.Slice((y * ScreenBounds.Width) + visible.X, visible.Width));
        }

        RefreshDimmed();
    }

    public uint PixelAt(Point point) => _original.Pixels()[(point.Y * ScreenBounds.Width) + point.X];

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _original.Dispose();
        _dimmed.Dispose();
    }
}