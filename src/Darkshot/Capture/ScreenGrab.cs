using Darkshot.Native;
using Darkshot.Output;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Darkshot.Capture;

// Reads the live screen. Everything here touches the real desktop; the decisions it feeds are in CaptureTargets.
internal static unsafe class ScreenGrab
{
    public static void CopyScreen(HDC target, Rectangle bounds, bool includeCursor)
    {
        var screen = PInvoke.GetDC(HWND.Null);
        try
        {
            // CAPTUREBLT includes layered windows (tooltips, menus, some app popups).
            PInvoke.BitBlt(target, 0, 0, bounds.Width, bounds.Height, screen, bounds.X, bounds.Y, ROP_CODE.SRCCOPY | ROP_CODE.CAPTUREBLT);
        }
        finally
        {
            _ = PInvoke.ReleaseDC(HWND.Null, screen);
        }

        if (includeCursor)
        {
            DrawCursor(target, bounds.Location);
        }

        PInvoke.GdiFlush();
    }

    // One-shot capture straight to an image: no dimmed copy, no overlay.
    public static RasterImage Grab(Rectangle bounds, bool includeCursor)
    {
        using var surface = new DibSurface(bounds.Size);
        CopyScreen(surface.Dc, bounds, includeCursor);
        return RasterImage.Crop(surface.Pixels(), bounds.Width, new Rectangle(Point.Empty, bounds.Size));
    }

    public static Rectangle MonitorAt(Point screen, bool workArea = false)
    {
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        PInvoke.GetMonitorInfo(PInvoke.MonitorFromPoint(screen, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST), &info);
        return ToRectangle(workArea ? info.rcWork : info.rcMonitor);
    }

    public static Point CursorPosition()
    {
        Point cursor;
        PInvoke.GetCursorPos(&cursor);
        return cursor;
    }

    public static ForegroundWindow? Foreground()
    {
        var window = PInvoke.GetForegroundWindow();
        if (window.IsNull)
        {
            return null;
        }

        Span<char> name = stackalloc char[64];
        var length = PInvoke.GetClassName(window, name);

        // Extended frame bounds leave out the invisible resize border and the drop shadow that GetWindowRect includes.
        RECT frame;
        if (PInvoke.DwmGetWindowAttribute(window, DWMWINDOWATTRIBUTE.DWMWA_EXTENDED_FRAME_BOUNDS, &frame, (uint)sizeof(RECT)).Failed)
        {
            PInvoke.GetWindowRect(window, &frame);
        }

        var bounds = ToRectangle(frame);
        var maximized = PInvoke.IsZoomed(window);
        var monitor = MonitorAt(new Point(bounds.X + (bounds.Width / 2), bounds.Y + (bounds.Height / 2)), workArea: maximized);
        return new ForegroundWindow(new string(name[..Math.Max(length, 0)]), bounds, maximized, monitor);
    }

    private static void DrawCursor(HDC target, Point origin)
    {
        var info = new CURSORINFO { cbSize = (uint)sizeof(CURSORINFO) };
        if (!PInvoke.GetCursorInfo(&info) || info.flags != CURSORINFO_FLAGS.CURSOR_SHOWING) // 0 = hidden, 2 = suppressed (touch/pen)
        {
            return;
        }

        var cursor = new HICON(info.hCursor.Value);
        ICONINFO icon;
        if (!PInvoke.GetIconInfo(cursor, &icon))
        {
            return;
        }

        try
        {
            PInvoke.DrawIconEx(target, info.ptScreenPos.X - (int)icon.xHotspot - origin.X, info.ptScreenPos.Y - (int)icon.yHotspot - origin.Y,
                cursor, 0, 0, 0, HBRUSH.Null, DI_FLAGS.DI_NORMAL);
        }
        finally
        {
            // GetIconInfo hands out copies of the cursor's bitmaps.
            PInvoke.DeleteObject(new HGDIOBJ(icon.hbmMask.Value));
            if (!icon.hbmColor.IsNull)
            {
                PInvoke.DeleteObject(new HGDIOBJ(icon.hbmColor.Value));
            }
        }
    }

    private static Rectangle ToRectangle(RECT r) => Rectangle.FromLTRB(r.left, r.top, r.right, r.bottom);
}

internal sealed record ForegroundWindow(string ClassName, Rectangle Bounds, bool Maximized, Rectangle Monitor);

// Which screen area each capture mode takes. Pure, so every rule is unit tested.
internal static class CaptureTargets
{
    // The desktop and taskbar are "foreground" when nothing else is; capturing them as a window makes no sense.
    private static readonly HashSet<string> ShellClasses = ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"];

    public static Rectangle Fullscreen(bool allMonitors, Rectangle virtualScreen, Rectangle monitorUnderCursor) =>
        allMonitors ? virtualScreen : monitorUnderCursor;

    // A maximized window's frame overhangs its monitor; anything off-screen can't be captured anyway.
    public static Rectangle? Window(ForegroundWindow? window, Rectangle virtualScreen)
    {
        if (window is null || ShellClasses.Contains(window.ClassName))
        {
            return null;
        }

        var visible = Rectangle.Intersect(window.Bounds, window.Maximized ? window.Monitor : virtualScreen);
        return visible.Width > 0 && visible.Height > 0 ? visible : null;
    }

    // The last region still has to fit the screen: monitors may have changed since.
    public static Rectangle? Repeat(Rectangle? last, Rectangle virtualScreen)
    {
        if (last is not { } region)
        {
            return null;
        }

        var visible = Rectangle.Intersect(region, virtualScreen);
        return visible.Width > 0 && visible.Height > 0 ? visible : null;
    }
}