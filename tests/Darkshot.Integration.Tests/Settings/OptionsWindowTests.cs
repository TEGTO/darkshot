using Darkshot.App;
using Darkshot.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Darkshot.Integration.Tests.Settings;

[NonParallelizable]
public sealed class OptionsWindowTests
{
    private const uint WmCommand = 0x0111;
    private const nuint IdCancel = 2;
    private readonly List<OptionsChoice> _applied = [];
    private OptionsErrors _answer = OptionsErrors.None;
    private int _closed;
    private OptionsWindow _window = null!;

    [SetUp]
    public void SetUp()
    {
        _applied.Clear();
        _answer = OptionsErrors.None;
        _closed = 0;
        var settings = new AppSettings { Format = ImageFormat.Jpeg, JpegQuality = 70, SaveFolder = @"D:\Shots", IncludeCursor = true, RepeatHotkey = string.Empty };
        _window = new OptionsWindow(settings, autostart: true, Apply, () => _closed++);
    }

    [TearDown]
    public void TearDown() => _window.Dispose();

    [Test]
    public void Read_Untouched_ReturnsInitialValues()
    {
        var choice = _window.Read();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(choice.Settings, Is.EqualTo(new AppSettings { Format = ImageFormat.Jpeg, JpegQuality = 70, SaveFolder = @"D:\Shots", IncludeCursor = true, RepeatHotkey = string.Empty }));
            Assert.That(choice.Autostart, Is.True);
        }
    }

    [Test]
    public void Read_HandEditedMagnifier_KeepsValues()
    {
        using var window = new OptionsWindow(new AppSettings { LoupeZoom = 10, LoupeSize = 150 }, false, Apply, () => _closed++);

        var settings = window.Read().Settings;

        Assert.That((settings.LoupeZoom, settings.LoupeSize), Is.EqualTo((10, 150)));
    }

    [Test]
    public void HotkeyBox_KeyPresses_RecordAndClear()
    {
        var box = _window.HotkeyBoxFor(AppCommand.CaptureRegion);

        PInvoke.SendMessage(box.Handle, PInvoke.WM_KEYDOWN, 0x78, 0); // F9
        var recorded = box.Value;
        PInvoke.SendMessage(box.Handle, PInvoke.WM_KEYDOWN, 0x10, 0); // Shift alone: ignored
        var afterModifier = box.Value;
        PInvoke.SendMessage(box.Handle, PInvoke.WM_KEYDOWN, 0x08, 0); // Backspace
        var cleared = box.Value;
        PInvoke.SendMessage(box.Handle, PInvoke.WM_KEYUP, 0x2C, 0); // PrintScreen only arrives as key-up

        using (Assert.EnterMultipleScope())
        {
            Assert.That(recorded, Is.EqualTo(new Hotkey(HotkeyModifiers.None, 0x78)));
            Assert.That(afterModifier, Is.EqualTo(recorded));
            Assert.That(cleared, Is.Null);
            Assert.That(box.Value, Is.EqualTo(Hotkey.PrintScreen()));
            Assert.That(_window.Read().Settings.RegionHotkey, Is.EqualTo("PrintScreen"));
        }
    }

    [Test]
    public void HotkeyBox_DialogKeys_StayWithTheDialog()
    {
        var box = _window.HotkeyBoxFor(AppCommand.CaptureRegion).Handle;

        using (Assert.EnterMultipleScope())
        {
            Assert.That((int)DialogCode(box, 0x09), Is.Zero, "Tab moves focus");
            Assert.That((int)DialogCode(box, 0x1B), Is.Zero, "Esc cancels");
            Assert.That((int)DialogCode(box, 0x78), Is.EqualTo(4), "F9 is ours (DLGC_WANTALLKEYS)");
            Assert.That((int)PInvoke.SendMessage(box, PInvoke.WM_GETDLGCODE, 0, 0).Value, Is.EqualTo(4));
            Assert.That((int)PInvoke.SendMessage(box, PInvoke.WM_CHAR, (nuint)'a', 0).Value, Is.Zero, "no beep");
        }
    }

    [Test]
    public void Paint_FocusedHotkeyBox_DrawsAccentFrame()
    {
        var box = _window.HotkeyBoxFor(AppCommand.CaptureFullscreen).Handle;
        _window.Show();
        PInvoke.SendMessage(box, PInvoke.WM_LBUTTONDOWN, 0, 0);
        var idle = FramePixel(_window.HotkeyBoxFor(AppCommand.CaptureRegion).Handle);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PInvoke.GetFocus(), Is.EqualTo(box), "click focuses the box");
            Assert.That(FramePixel(box), Is.EqualTo(0x8B5CF6u), "focused: violet frame");
            Assert.That(idle, Is.Not.EqualTo(0x8B5CF6u), "unfocused: grey frame");
        }
    }

    // PW_RENDERFULLCONTENT reads the window itself, even while other windows cover it.
    private static uint FramePixel(HWND box)
    {
        using var surface = new Darkshot.Native.DibSurface(new System.Drawing.Size(40, 20));
        PrintWindow(box, surface.Dc, 2);
        return surface.Pixels()[40 * 10] & 0xFFFFFF;
    }

    [Test]
    public void Ok_Errors_StayOpenAndShowThem()
    {
        _answer = new OptionsErrors(new Dictionary<AppCommand, string> { [AppCommand.CaptureWindow] = "Used twice" }, "Bad folder");

        _window.Ok();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_applied, Has.Count.EqualTo(1));
            Assert.That(_closed, Is.Zero);
            Assert.That(_window.HotkeyError(AppCommand.CaptureWindow), Is.EqualTo("Used twice"));
            Assert.That(_window.HotkeyError(AppCommand.CaptureRegion), Is.Empty);
            Assert.That(_window.FormError, Is.EqualTo("Bad folder"));
        }
    }

    [Test]
    public void Ok_Accepted_ClosesOnce()
    {
        _window.Ok();
        _window.Ok();

        Assert.That(_closed, Is.EqualTo(1));
    }

    [Test]
    public void CancelButton_ClosesWithoutApplying()
    {
        PInvoke.SendMessage(_window.Handle, WmCommand, IdCancel, 0);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_applied, Is.Empty);
            Assert.That(_closed, Is.EqualTo(1));
            Assert.That(IsWindowVisible(_window.Handle), Is.False);
        }
    }

    [Test]
    public void Window_FitsOnTheMonitor()
    {
        PInvoke.GetWindowRect(_window.Handle, out var bounds);
        var work = Darkshot.Capture.ScreenGrab.MonitorAt(Darkshot.Capture.ScreenGrab.CursorPosition(), workArea: true);

        Assert.That(work.Contains(System.Drawing.Rectangle.FromLTRB(bounds.left, bounds.top, bounds.right, bounds.bottom)), Is.True);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(HWND hwnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool PrintWindow(HWND hwnd, Windows.Win32.Graphics.Gdi.HDC dc, uint flags);

    private static nint DialogCode(HWND box, nuint key)
    {
        var message = new Windows.Win32.UI.WindowsAndMessaging.MSG { hwnd = box, message = PInvoke.WM_KEYDOWN, wParam = key };
        var pinned = System.Runtime.InteropServices.GCHandle.Alloc(message, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            return PInvoke.SendMessage(box, PInvoke.WM_GETDLGCODE, key, pinned.AddrOfPinnedObject()).Value;
        }
        finally
        {
            pinned.Free();
        }
    }

    private OptionsErrors Apply(OptionsChoice choice)
    {
        _applied.Add(choice);
        return _answer;
    }
}