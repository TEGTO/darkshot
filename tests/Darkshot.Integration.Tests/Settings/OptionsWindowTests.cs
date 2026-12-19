using Darkshot.App;
using Darkshot.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Darkshot.Integration.Tests.Settings;

[NonParallelizable]
public sealed partial class OptionsWindowTests
{
    private const uint WmCommand = 0x0111;
    private const nuint IdCancel = 2;
    private const uint BmClick = 0x00F5;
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

    private static string Text(HWND control)
    {
        Span<char> buffer = new char[PInvoke.GetWindowTextLength(control) + 1];
        return new string(buffer[..PInvoke.GetWindowText(control, buffer)]);
    }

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

    [TestCase("250", "100", 100)]
    [TestCase("0", "0", 0)]
    [TestCase("", "", 70)]
    public void QualityBox_Typed_CappedAt100(string typed, string shown, int saved)
    {
        PInvoke.SetWindowText(_window.QualityBox, typed);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(_window.QualityBox), Is.EqualTo(shown));
            Assert.That(_window.Read().Settings.JpegQuality, Is.EqualTo(saved), "empty keeps the old value");
        }
    }

    [Test]
    public void Read_MagnifierOff_KeepsZoomAndSize()
    {
        using var window = new OptionsWindow(new AppSettings { ShowLoupe = false, LoupeZoom = 12 }, false, Apply, () => _closed++);

        var settings = window.Read().Settings;

        Assert.That((settings.ShowLoupe, settings.LoupeZoom), Is.EqualTo((false, 12)));
    }

    [Test]
    public void Read_HandEditedMagnifier_KeepsValues()
    {
        using var window = new OptionsWindow(new AppSettings { LoupeZoom = 10, LoupeSize = 150 }, false, Apply, () => _closed++);

        var settings = window.Read().Settings;

        Assert.That((settings.LoupeZoom, settings.LoupeSize), Is.EqualTo((10, 150)));
    }

    [Test]
    public void HotkeyBox_KeyPresses_Record()
    {
        var box = _window.HotkeyBoxFor(AppCommand.CaptureRegion);

        PInvoke.SendMessage(box.Handle, PInvoke.WM_KEYDOWN, 0x78, 0); // F9
        var recorded = box.Value;
        PInvoke.SendMessage(box.Handle, PInvoke.WM_KEYDOWN, 0x10, 0); // Shift alone: waits for a key
        PInvoke.SendMessage(box.Handle, PInvoke.WM_KEYDOWN, 0x08, 0); // Backspace: not a hotkey key
        var afterOthers = box.Value;
        PInvoke.SendMessage(box.Handle, PInvoke.WM_KEYUP, 0x2C, 0); // PrintScreen only arrives as key-up

        using (Assert.EnterMultipleScope())
        {
            Assert.That(recorded, Is.EqualTo(new Hotkey(HotkeyModifiers.None, 0x78)));
            Assert.That(afterOthers, Is.EqualTo(recorded));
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

    // PW_RENDERFULLCONTENT reads the window itself, even while other windows cover it. x = 2 skips the sunken edge.
    private static uint FramePixel(HWND box)
    {
        using var surface = new Darkshot.Native.DibSurface(new System.Drawing.Size(40, 20));
        PrintWindow(box, surface.Dc, 2);
        return surface.Pixels()[(40 * 10) + 2] & 0xFFFFFF;
    }

    [Test]
    public void HotkeyCheck_Unbound_ShowsDefaultGreyedAndUnticked()
    {
        var box = _window.HotkeyBoxFor(AppCommand.RepeatRegion);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(IsChecked(_window.HotkeyCheckFor(AppCommand.RepeatRegion)), Is.False);
            Assert.That(IsWindowEnabled(box.Handle), Is.False);
            Assert.That(box.Value, Is.EqualTo(Hotkey.PrintScreen(HotkeyModifiers.Control)), "the default, ready to tick");
        }
    }

    [Test]
    public void HotkeyCheck_Toggled_EnablesBoxAndBindsOrUnbinds()
    {
        var check = _window.HotkeyCheckFor(AppCommand.CaptureWindow);
        var repeat = _window.HotkeyCheckFor(AppCommand.RepeatRegion);

        PInvoke.SendMessage(check, BmClick, 0, 0);
        PInvoke.SendMessage(repeat, BmClick, 0, 0);
        var settings = _window.Read().Settings;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(IsWindowEnabled(_window.HotkeyBoxFor(AppCommand.CaptureWindow).Handle), Is.False);
            Assert.That(settings.WindowHotkey, Is.Empty, "unticked: no hotkey");
            Assert.That(IsWindowEnabled(_window.HotkeyBoxFor(AppCommand.RepeatRegion).Handle), Is.True);
            Assert.That(settings.RepeatHotkey, Is.EqualTo("Ctrl+PrintScreen"), "ticked: the default");
        }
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

    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint hwnd);

    private static bool IsWindowEnabled(HWND hwnd) => PInvoke.IsWindowEnabled(hwnd);

    private static bool IsChecked(HWND check) => PInvoke.SendMessage(check, PInvoke.BM_GETCHECK, 0, 0).Value == 1;

    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static partial bool PrintWindow(nint hwnd, nint dc, uint flags);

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