using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Darkshot.Perf.Tests.Footprint;

// Measures the real Native AOT build (artifacts/publish), not the JIT test build: only that one has the shipped footprint.
[Category("Footprint")]
[NonParallelizable]
public sealed class IdleFootprintTests
{
    private const long MaxIdlePrivateBytes = 6 * 1024 * 1024;
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan IdleWindow = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan MaxIdleCpu = TimeSpan.FromMilliseconds(50);
    // G6 is 150 ms for the app itself; Process.Start and polling add a little on top.
    private static readonly TimeSpan MaxStartup = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaxHotkeyToOverlay = TimeSpan.FromMilliseconds(100);
    private const long MaxGrowthAfterCapture = 1024 * 1024;
    private const uint WmHotkey = 0x0312;
    private const uint WmKeyDown = 0x0100;
    private const nuint VkEscape = 0x1B;
    private const nuint CaptureRegionHotkeyId = 1; // AppCommand.CaptureRegion

    private Process _app = null!;
    private TimeSpan _startup;

    [OneTimeSetUp]
    public async Task StartPublishedApp()
    {
        var exe = PublishedExe();
        Assume.That(File.Exists(exe), Is.True, $"published exe not found at {exe}; run publish.sh or dotnet publish first");
        // Fail, not skip: publish.sh must never treat an unmeasured build as within budget.
        Assert.That(FindWindowW("Darkshot.Main", null) == 0, Is.True, "another Darkshot is already running; close it first");

        // Defender scans a freshly written exe on its first launch; measure the second one, like a real autostart.
        var (warmUp, _) = await LaunchAsync(exe);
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
            Assert.That(overlay != 0, Is.True, "overlay window never appeared");
            Assert.That(shown, Is.LessThanOrEqualTo(MaxHotkeyToOverlay), "G3: hotkey to visible overlay");
            Assert.That(FindWindowW("Darkshot.Overlay", null) == 0, Is.True, "Esc without a selection must close the overlay");
            Assert.That(afterBytes - idleBytes, Is.LessThanOrEqualTo(MaxGrowthAfterCapture), "G4: memory must return to idle after the overlay closes");
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindowW(string className, string? windowName);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessageW(nint hwnd, uint msg, nuint wParam, nint lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint hwnd);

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