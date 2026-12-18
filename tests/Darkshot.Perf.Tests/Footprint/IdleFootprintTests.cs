using System.Diagnostics;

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

    private Process _app = null!;

    [OneTimeSetUp]
    public async Task StartPublishedApp()
    {
        var exe = PublishedExe();
        Assume.That(File.Exists(exe), Is.True, $"published exe not found at {exe}; run publish.sh or dotnet publish first");

        _app = Process.Start(exe)!;
        await Task.Delay(SettleTime);
        Assume.That(_app.HasExited, Is.False, "another Darkshot is already running; close it first");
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
    public void Idle_PrivateBytes_StayWithinBudget()
    {
        _app.Refresh();

        Assert.That(_app.PrivateMemorySize64, Is.LessThanOrEqualTo(MaxIdlePrivateBytes),
            $"idle private bytes {_app.PrivateMemorySize64 / 1024} KB exceed the budget");
    }

    [Test]
    public async Task Idle_Cpu_IsNearZero()
    {
        _app.Refresh();
        var before = _app.TotalProcessorTime;
        await Task.Delay(IdleWindow);
        _app.Refresh();

        var used = _app.TotalProcessorTime - before;
        Assert.That(used, Is.LessThanOrEqualTo(MaxIdleCpu), $"idle app used {used.TotalMilliseconds} ms CPU in {IdleWindow}");
    }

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