using Darkshot.Capture;
using Darkshot.TestSupport;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Darkshot.Perf.Tests.Footprint;

// Measures the real Native AOT build (artifacts/publish), not the JIT test build: only that one has the shipped footprint.
[Category("Footprint")]
[NonParallelizable]
public sealed partial class IdleFootprintTests
{
    private const long MaxIdlePrivateBytes = 6 * 1024 * 1024;
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan IdleWindow = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan MaxIdleCpu = TimeSpan.FromMilliseconds(50);
    // G6 is 150 ms for the app itself; Process.Start and polling add a little on top.
    private static readonly TimeSpan MaxStartup = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(5);
    // Counts until the first frame is on screen: a layered window is painted before it is shown (0.9.9: 80–125 ms).
    private static readonly TimeSpan MaxHotkeyToOverlay = TimeSpan.FromMilliseconds(130);
    private const long MaxGrowthAfterCapture = 1024 * 1024;
    // Heap use between two readings varies by up to ~1.2 MB; anything really left behind is bigger (a full screen is 9 MB, the test pin 2.7 MB).
    private const long MaxLeftBehind = 2 * 1024 * 1024;
    private const long PinBytes = 1000 * 700 * 4;
    private const uint WmHotkey = 0x0312;
    private const uint WmKeyDown = 0x0100;
    private const nuint VkEscape = 0x1B;
    private const nuint VkReturn = 0x0D;
    private const nuint VkR = 0x52;
    private const uint WmMouseMove = 0x0200;
    private const uint WmLButtonDown = 0x0201;
    private const uint WmLButtonUp = 0x0202;
    private const nuint MkLButton = 0x0001;
    private const uint CfDib = 8;
    private const nint PerMonitorAwareV2 = -4;
    private const nuint CaptureRegionHotkeyId = 1; // AppCommand values
    private const nuint CaptureFullscreenHotkeyId = 2;
    private const nuint CaptureWindowHotkeyId = 3;
    private const nuint RepeatRegionHotkeyId = 4;
    private const nuint OptionsCommandId = 5;
    private const uint WmClose = 0x0010;
    private const int TestHotkeyId = 0x7FFF;
    private const uint ModControl = 0x2;
    private const uint ModNoRepeat = 0x4000;
    private const uint VkSnapshot = 0x2C;
    // Hotkey to clipboard varies 95–190 ms on the same machine and build; 250 still catches an extra screen-sized copy.
    private static readonly TimeSpan MaxInstantCapture = TimeSpan.FromMilliseconds(250);

    private const long MaxExeBytes = 5 * 1024 * 1024;
    private Process _app = null!;
    private TimeSpan _startup;
    private UserSettingsGuard? _settings;
    private bool _firstRunWroteSettings;

    [OneTimeSetUp]
    public async Task StartPublishedApp()
    {
        // Otherwise Windows rescales the mouse coordinates we post into the per-monitor-aware overlay.
        SetProcessDpiAwarenessContext(PerMonitorAwareV2);
        var exe = PublishedExe();
        Assume.That(File.Exists(exe), Is.True, $"published exe not found at {exe}; run publish.sh or dotnet publish first");
        // Fail, not skip: publish.sh must never treat an unmeasured build as within budget.
        Assert.That(FindWindowW("Darkshot.Main", null), Is.EqualTo(nint.Zero), "another Darkshot is already running; close it first");

        _settings = new UserSettingsGuard();

        // Defender scans a freshly written exe on its first launch; measure the second one, like a real autostart.
        var (warmUp, _) = await LaunchAsync(exe);
        _firstRunWroteSettings = await WaitUntilAsync(() => File.Exists(UserSettingsGuard.SettingsFile));
        warmUp.Kill();
        await warmUp.WaitForExitAsync();
        warmUp.Dispose();

        (_app, _startup) = await LaunchAsync(exe);
        await Task.Delay(SettleTime);
    }

    private static async Task<(Process App, TimeSpan Startup)> LaunchAsync(string exe)
    {
        var clock = Stopwatch.StartNew();
        var app = Process.Start(exe)!;
        while (FindWindowW("Darkshot.Main", null) == 0 && clock.Elapsed < StartupTimeout)
        {
            await Task.Delay(1);
        }

        return (app, clock.Elapsed);
    }

    [OneTimeTearDown]
    public void StopApp()
    {
        if (_app is { HasExited: false })
        {
            _app.Kill();
            _app.WaitForExit();
        }

        _app?.Dispose();
        _settings?.Dispose();
    }

    [Test]
    [Order(0)]
    public void FirstRun_WritesSettings_SoTheWelcomeShowsOnce()
    {
        Assert.That(_firstRunWroteSettings, Is.True);
    }

    [Test]
    [Order(0)]
    public void Exe_Size_StaysWithinBudget()
    {
        var size = new FileInfo(PublishedExe()).Length;

        TestContext.Out.WriteLine($"Exe size: {size / 1024} KB");
        Assert.That(size, Is.LessThanOrEqualTo(MaxExeBytes), "G5");
    }

    [Test]
    [Order(1)]
    public void Idle_PrivateBytes_StayWithinBudget()
    {
        _app.Refresh();

        TestContext.Out.WriteLine($"Idle private bytes: {_app.PrivateMemorySize64 / 1024} KB");
        Assert.That(_app.PrivateMemorySize64, Is.LessThanOrEqualTo(MaxIdlePrivateBytes),
            $"idle private bytes {_app.PrivateMemorySize64 / 1024} KB exceed the budget");
    }

    [Test]
    [Order(2)]
    public async Task Idle_Cpu_IsNearZero()
    {
        _app.Refresh();
        var before = _app.TotalProcessorTime;
        await Task.Delay(IdleWindow);
        _app.Refresh();

        var used = _app.TotalProcessorTime - before;
        await TestContext.Out.WriteLineAsync($"Idle CPU: {used.TotalMilliseconds:F0} ms in {IdleWindow.TotalSeconds:F0} s");
        Assert.That(used, Is.LessThanOrEqualTo(MaxIdleCpu), $"idle app used {used.TotalMilliseconds} ms CPU in {IdleWindow}");
    }

    [Test]
    [Order(3)]
    public void Startup_TrayWindowReady_WithinBudget()
    {
        TestContext.Out.WriteLine($"Startup: {_startup.TotalMilliseconds:F0} ms");
        Assert.That(_startup, Is.LessThanOrEqualTo(MaxStartup), $"tray window took {_startup.TotalMilliseconds:F0} ms to appear");
    }

    // Runs last: a capture allocates frame buffers, so it must not skew the idle measurements above.
    // Shows the real overlay over the real screen for a moment; nothing is saved.
    [Test]
    [Order(4)]
    public async Task Capture_HotkeyToOverlayAndBack_WithinBudget()
    {
        _app.Refresh();
        var idleBytes = _app.PrivateMemorySize64;
        var main = FindWindowW("Darkshot.Main", null);

        var clock = Stopwatch.StartNew();
        PostMessageW(main, WmHotkey, CaptureRegionHotkeyId, 0);
        nint overlay;
        while (((overlay = FindWindowW("Darkshot.Overlay", null)) == 0 || !IsWindowVisible(overlay)) && clock.Elapsed < StartupTimeout)
        {
            await Task.Yield();
        }

        var shown = clock.Elapsed;
        await Task.Delay(TimeSpan.FromMilliseconds(300));
        PostMessageW(overlay, WmKeyDown, VkEscape, 0);
        await Task.Delay(TimeSpan.FromSeconds(1));
        _app.Refresh();
        var afterBytes = _app.PrivateMemorySize64;

        await TestContext.Out.WriteLineAsync($"Hotkey to overlay: {shown.TotalMilliseconds:F0} ms");
        await TestContext.Out.WriteLineAsync($"Private bytes idle / after capture: {idleBytes / 1024} KB / {afterBytes / 1024} KB");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(overlay, Is.Not.EqualTo(nint.Zero), "overlay window never appeared");
            Assert.That(shown, Is.LessThanOrEqualTo(MaxHotkeyToOverlay), "G3: hotkey to visible overlay");
            Assert.That(FindWindowW("Darkshot.Overlay", null), Is.EqualTo(nint.Zero), "Esc without a selection must close the overlay");
            Assert.That(afterBytes - idleBytes, Is.LessThanOrEqualTo(MaxGrowthAfterCapture), "G4: memory must return to idle after the overlay closes");
        }
    }

    // Exercises WIC + clipboard COM inside the AOT exe, which the JIT integration tests can't prove.
    [Test]
    [Order(5)]
    public async Task Copy_SelectThenEnter_PutsSelectionOnClipboardWithoutLeaking()
    {
        _app.Refresh();
        var before = _app.PrivateMemorySize64;
        var (firstTime, size) = await CopyOnceAsync();
        var afterFirst = _app.PrivateMemorySize64;
        await CopyOnceAsync();
        var afterSecond = _app.PrivateMemorySize64;

        await TestContext.Out.WriteLineAsync($"Enter to overlay closed (copy done): {firstTime.TotalMilliseconds:F0} ms");
        await TestContext.Out.WriteLineAsync($"Private bytes before / after 1st / after 2nd copy: {before / 1024} / {afterFirst / 1024} / {afterSecond / 1024} KB");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_app.HasExited, Is.False, "the app must survive drawing and copying");
            Assert.That(FindWindowW("Darkshot.Overlay", null), Is.EqualTo(nint.Zero), "Enter must copy and close");
            Assert.That(size, Is.EqualTo((100, 50)), "clipboard CF_DIB size");
            // The first copy loads WIC/COM once and keeps it; any growth on later copies would be a leak.
            Assert.That(afterSecond - afterFirst, Is.LessThanOrEqualTo(MaxLeftBehind), "repeat copy must not grow memory");
            Assert.That(afterSecond, Is.LessThanOrEqualTo(MaxIdlePrivateBytes), "G1 budget still holds after copying");
        }
    }

    private async Task<(TimeSpan Elapsed, (int Width, int Height) Size)> CopyOnceAsync()
    {
        var overlay = await OpenOverlayAsync();
        PostMessageW(overlay, WmLButtonDown, MkLButton, Coords(10, 10));
        PostMessageW(overlay, WmMouseMove, MkLButton, Coords(60, 30));
        PostMessageW(overlay, WmLButtonUp, 0, Coords(110, 60));
        // Draw a rectangle annotation too, so the rasterizer and toolbars run inside the AOT build.
        PostMessageW(overlay, WmKeyDown, VkR, 0);
        PostMessageW(overlay, WmLButtonDown, MkLButton, Coords(20, 20));
        PostMessageW(overlay, WmMouseMove, MkLButton, Coords(60, 40));
        PostMessageW(overlay, WmLButtonUp, 0, Coords(80, 50));
        PostMessageW(overlay, WmKeyDown, VkReturn, 0);

        var clock = Stopwatch.StartNew();
        while (FindWindowW("Darkshot.Overlay", null) != 0 && clock.Elapsed < StartupTimeout)
        {
            await Task.Yield();
        }

        var elapsed = clock.Elapsed;
        await Task.Delay(TimeSpan.FromSeconds(1));
        _app.Refresh();
        return (elapsed, ClipboardDibSize());
    }

    // Shift/Alt+PrintScreen go straight to the clipboard; Ctrl+PrintScreen reopens the last region (100×50 from Order 5).
    [Test]
    [Order(6)]
    public async Task InstantAndRepeatCaptures_FillClipboardAndKeepMemory()
    {
        _app.Refresh();
        var before = _app.PrivateMemorySize64;
        var main = FindWindowW("Darkshot.Main", null);

        var fullscreen = await HotkeyToClipboardAsync(main, CaptureFullscreenHotkeyId);
        var (Width, Height) = ClipboardDibSize();
        var expected = CaptureTargets.Window(ScreenGrab.Foreground(), CapturedScreen.VirtualScreen())?.Size; // whatever is in front
        var window = await HotkeyToClipboardAsync(main, CaptureWindowHotkeyId);
        var windowSize = ClipboardDibSize();

        PostMessageW(main, WmHotkey, RepeatRegionHotkeyId, 0);
        var overlay = await WaitForOverlayAsync();
        PostMessageW(overlay, WmKeyDown, VkReturn, 0);
        await WaitUntilAsync(() => FindWindowW("Darkshot.Overlay", null) == 0);
        await Task.Delay(TimeSpan.FromMilliseconds(500));
        var repeatSize = ClipboardDibSize();
        _app.Refresh();

        await TestContext.Out.WriteLineAsync($"Fullscreen hotkey to clipboard: {fullscreen?.TotalMilliseconds:F0} ms ({Width}x{Height})");
        await TestContext.Out.WriteLineAsync($"Window hotkey to clipboard: {window?.TotalMilliseconds:F0} ms");
        await TestContext.Out.WriteLineAsync($"Private bytes before / after: {before / 1024} / {_app.PrivateMemorySize64 / 1024} KB");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_app.HasExited, Is.False);
            Assert.That(fullscreen, Is.Not.Null.And.LessThanOrEqualTo(MaxInstantCapture), "fullscreen capture");
            Assert.That(Width, Is.GreaterThanOrEqualTo(640), "a whole monitor");
            if (expected is { } size)
            {
                Assert.That(window, Is.Not.Null.And.LessThanOrEqualTo(MaxInstantCapture), "window capture");
                Assert.That(windowSize, Is.EqualTo((size.Width, size.Height)), "the window in front, nothing more or less");
            }
            else
            {
                Assert.That(window, Is.Null, "nothing capturable in front (desktop or taskbar): nothing captured");
            }
            Assert.That(repeatSize, Is.EqualTo((100, 50)), "repeat reopens the last region");
            Assert.That(_app.PrivateMemorySize64 - before, Is.LessThanOrEqualTo(MaxLeftBehind), "instant captures free their bitmap");
        }
    }

    [Test]
    [Order(7)]
    public async Task Pin_ToolbarButtonThenEsc_OpensAndFreesPin()
    {
        _app.Refresh();
        var before = _app.PrivateMemorySize64;
        var overlay = await OpenOverlayAsync();
        PostMessageW(overlay, WmLButtonDown, MkLButton, Coords(300, 250));
        PostMessageW(overlay, WmLButtonUp, 0, Coords(1300, 950)); // 1000×700: big enough that a leaked pin bitmap stands out from heap noise
        await Task.Delay(TimeSpan.FromMilliseconds(200));

        // Same placement rule as Toolbars.Place: the actions bar sits right-aligned below the selection.
        var scale = GetDpiForWindow(overlay) / 96.0;
        int button = (int)Math.Round(28 * scale), gap = (int)Math.Round(6 * scale);
        var pinButton = Coords(1300 - (5 * button) + (button * 3 / 2), 950 + gap + (button / 2));
        PostMessageW(overlay, WmLButtonDown, MkLButton, pinButton);
        PostMessageW(overlay, WmLButtonUp, 0, pinButton);

        var pinShown = await WaitUntilAsync(() => IsWindowVisible(FindWindowW("Darkshot.Pin", null)));
        // The pin appears just before the overlay frees its full-screen capture; measure once that is gone.
        await WaitUntilAsync(() => FindWindowW("Darkshot.Overlay", null) == 0);
        await Task.Delay(TimeSpan.FromMilliseconds(500));
        _app.Refresh();
        var withPin = _app.PrivateMemorySize64;
        PostMessageW(FindWindowW("Darkshot.Pin", null), WmKeyDown, VkEscape, 0);
        var pinGone = await WaitUntilAsync(() => FindWindowW("Darkshot.Pin", null) == 0);
        await Task.Delay(TimeSpan.FromMilliseconds(500));
        _app.Refresh();

        await TestContext.Out.WriteLineAsync($"Private bytes before / with pin / after closing it: {before / 1024} / {withPin / 1024} / {_app.PrivateMemorySize64 / 1024} KB");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_app.HasExited, Is.False);
            Assert.That(pinShown, Is.True, "Pin button opens a pin window");
            Assert.That(FindWindowW("Darkshot.Overlay", null), Is.EqualTo(nint.Zero), "pinning closes the overlay");
            Assert.That(withPin - before, Is.LessThanOrEqualTo(PinBytes + MaxGrowthAfterCapture), "an open 1000×700 pin costs about its pixels");
            Assert.That(pinGone, Is.True, "Esc closes the pin");
            Assert.That(_app.PrivateMemorySize64 - before, Is.LessThanOrEqualTo(MaxLeftBehind), "a closed pin frees its bitmap");
        }
    }

    // The Options command id goes through the same WM_HOTKEY path as the tray menu pick, without driving the menu.
    // While Options is open the app holds no hotkeys, so this process can take Ctrl+PrintScreen; after closing it can't.
    [Test]
    [Order(8)]
    public async Task Options_OpenThenClose_PausesHotkeysAndFreesWindow()
    {
        _app.Refresh();
        var before = _app.PrivateMemorySize64;
        PostMessageW(FindWindowW("Darkshot.Main", null), WmHotkey, OptionsCommandId, 0);
        var shown = await WaitUntilAsync(() => IsWindowVisible(FindWindowW("Darkshot.Options", null)));
        await Task.Delay(TimeSpan.FromMilliseconds(300));
        _app.Refresh();
        var withOptions = _app.PrivateMemorySize64;
        var pausedHotkeyFree = RegisterHotKey(0, TestHotkeyId, ModControl | ModNoRepeat, VkSnapshot);
        UnregisterHotKey(0, TestHotkeyId);

        PostMessageW(FindWindowW("Darkshot.Options", null), WmClose, 0, 0);
        var closed = await WaitUntilAsync(() => FindWindowW("Darkshot.Options", null) == 0);
        await Task.Delay(TimeSpan.FromMilliseconds(500));
        var restoredHotkeyTaken = !RegisterHotKey(0, TestHotkeyId, ModControl | ModNoRepeat, VkSnapshot);
        UnregisterHotKey(0, TestHotkeyId);
        _app.Refresh();

        await TestContext.Out.WriteLineAsync($"Private bytes before / with Options / after closing it: {before / 1024} / {withOptions / 1024} / {_app.PrivateMemorySize64 / 1024} KB");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(shown, Is.True, "Options window opens");
            Assert.That(pausedHotkeyFree, Is.True, "hotkeys are paused while Options is open");
            Assert.That(closed, Is.True, "WM_CLOSE closes and disposes Options");
            Assert.That(restoredHotkeyTaken, Is.True, "hotkeys are back after Options closes");
            Assert.That(withOptions - before, Is.LessThanOrEqualTo(MaxGrowthAfterCapture), "an open Options window is cheap");
            Assert.That(_app.PrivateMemorySize64 - before, Is.LessThanOrEqualTo(MaxLeftBehind), "a closed Options window frees its controls");
        }
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint hwnd, int id);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint hwnd);

    // Time from the hotkey until the clipboard changes, or null if it never does.
    private static async Task<TimeSpan?> HotkeyToClipboardAsync(nint main, nuint hotkeyId)
    {
        var sequence = GetClipboardSequenceNumber();
        var clock = Stopwatch.StartNew();
        PostMessageW(main, WmHotkey, hotkeyId, 0);
        var changed = await WaitUntilAsync(() => GetClipboardSequenceNumber() != sequence);
        var elapsed = clock.Elapsed;
        await Task.Delay(TimeSpan.FromMilliseconds(300)); // let clipboard viewers let go before the next read
        return changed ? elapsed : null;
    }

    private static async Task<nint> WaitForOverlayAsync()
    {
        await WaitUntilAsync(() => IsWindowVisible(FindWindowW("Darkshot.Overlay", null)));
        return FindWindowW("Darkshot.Overlay", null);
    }

    private static async Task<bool> WaitUntilAsync(Func<bool> condition)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            if (clock.Elapsed > StartupTimeout)
            {
                return false;
            }

            await Task.Yield();
        }

        return true;
    }

    [LibraryImport("user32.dll")]
    private static partial uint GetClipboardSequenceNumber();

    private static async Task<nint> OpenOverlayAsync()
    {
        PostMessageW(FindWindowW("Darkshot.Main", null), WmHotkey, CaptureRegionHotkeyId, 0);
        var clock = Stopwatch.StartNew();
        nint overlay;
        while (((overlay = FindWindowW("Darkshot.Overlay", null)) == 0 || !IsWindowVisible(overlay)) && clock.Elapsed < StartupTimeout)
        {
            await Task.Yield();
        }

        Assert.That(overlay, Is.Not.EqualTo(nint.Zero), "overlay window never appeared");
        return overlay;
    }

    private static nint Coords(int x, int y) => (y << 16) | (x & 0xFFFF);

    private static (int Width, int Height) ClipboardDibSize()
    {
        // Clipboard history (and other viewers) open the clipboard right after each change; retry like the app does.
        var opened = OpenClipboard(0);
        for (var attempt = 1; !opened && attempt < 20; attempt++)
        {
            Thread.Sleep(25);
            opened = OpenClipboard(0);
        }

        Assert.That(opened, Is.True, "OpenClipboard");
        try
        {
            var memory = GetClipboardData(CfDib);
            Assert.That(memory, Is.Not.Zero, "no CF_DIB on the clipboard");
            var header = GlobalLock(memory);
            try
            {
                return (Marshal.ReadInt32(header, 4), Marshal.ReadInt32(header, 8));
            }
            finally
            {
                GlobalUnlock(memory);
            }
        }
        finally
        {
            CloseClipboard();
        }
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(nint owner);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();

    [LibraryImport("user32.dll")]
    private static partial nint GetClipboardData(uint format);

    [LibraryImport("kernel32.dll")]
    private static partial nint GlobalLock(nint memory);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(nint memory);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetProcessDpiAwarenessContext(nint context);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowW(string className, string? windowName);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessageW(nint hwnd, uint msg, nuint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint hwnd);

    private static string PublishedExe()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Darkshot.slnx")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir?.FullName ?? AppContext.BaseDirectory, "artifacts", "publish", "Darkshot.exe");
    }
}