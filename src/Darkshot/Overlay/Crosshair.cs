using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Darkshot.Overlay;

// The system cross cursor is a thin line with no outline, lost on white inside the selection.
// This one is a white core with a dark outline, so it shows on any background.
internal static unsafe class Crosshair
{
    private const uint Core = 0xFFFFFFFF;
    private const uint Outline = 0xFF1E1E24;

    // Premultiplied BGRA, size×size, hotspot at (size / 2, size / 2); size should be odd.
    public static uint[] Pixels(int size, int core)
    {
        var pixels = new uint[size * size];
        var centre = size / 2;
        var half = core / 2;
        var gap = Math.Max(2, core * 2); // a clear centre so the exact pixel under the hotspot stays visible

        void Paint(int from, int to, uint color)
        {
            for (var along = 0; along < size; along++)
            {
                if (Math.Abs(along - centre) <= gap)
                {
                    continue;
                }

                for (var across = centre - half + from; across <= centre - half + core - 1 + to; across++)
                {
                    pixels[(along * size) + across] = color; // vertical arm
                    pixels[(across * size) + along] = color; // horizontal arm
                }
            }
        }

        Paint(-1, 1, Outline);
        Paint(0, 0, Core);
        return pixels;
    }

    // Sized like the system cursors for this DPI; the caller destroys it with DestroyCursor.
    public static HCURSOR Create(uint dpi)
    {
        var system = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 14393)
            ? PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXCURSOR, dpi)
            : (int)Math.Round(32 * dpi / 96.0);
        var size = (system - 1) | 1; // odd, so the hotspot is a real centre pixel
        var core = Math.Max(1, (int)Math.Round(dpi / 96.0));
        var pixels = Pixels(size - 2, core); // inside the bitmap, with a 1 px margin for the outline

        var info = new BITMAPINFO
        {
            bmiHeader = new BITMAPINFOHEADER
            {
                biSize = (uint)sizeof(BITMAPINFOHEADER),
                biWidth = size,
                biHeight = -size,
                biPlanes = 1,
                biBitCount = 32,
            },
        };
        void* bits;
        var color = PInvoke.CreateDIBSection(HDC.Null, &info, DIB_USAGE.DIB_RGB_COLORS, &bits, HANDLE.Null, 0);
        var target = new Span<uint>(bits, size * size);
        for (var y = 0; y < size - 2; y++)
        {
            pixels.AsSpan(y * (size - 2), size - 2).CopyTo(target[(((y + 1) * size) + 1)..]);
        }

        // With a 32bpp alpha colour bitmap Windows ignores the mask, but CreateIconIndirect still wants one.
        var mask = PInvoke.CreateBitmap(size, size, 1, 1, null);
        var icon = new ICONINFO { fIcon = false, xHotspot = (uint)(size / 2), yHotspot = (uint)(size / 2), hbmColor = color, hbmMask = mask };
        var cursor = PInvoke.CreateIconIndirect(&icon);
        PInvoke.DeleteObject(new HGDIOBJ(color.Value));
        PInvoke.DeleteObject(new HGDIOBJ(mask.Value));
        return new HCURSOR(cursor.Value);
    }
}