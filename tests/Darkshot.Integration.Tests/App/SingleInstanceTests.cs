using System.Diagnostics;
using Darkshot.TestSupport;

namespace Darkshot.Integration.Tests.App;

[NonParallelizable]
public sealed class SingleInstanceTests
{
    private static readonly TimeSpan StartupGrace = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(10);

    [Test]
    public async Task Launch_SecondInstance_ExitsWhileFirstKeepsRunning()
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "Darkshot.exe");
        Assume.That(File.Exists(exe), Is.True, $"app host not found at {exe}");

        using var settings = new UserSettingsGuard();
        using var first = Process.Start(exe);
        try
        {
            await Task.Delay(StartupGrace);
            Assume.That(first.HasExited, Is.False, "another Darkshot is already running; close it first");
            using var second = Process.Start(exe);

            var secondExited = second.WaitForExit(ExitTimeout);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(secondExited, Is.True, "second instance must exit on its own");
                Assert.That(second.ExitCode, Is.Zero, "second instance must exit cleanly");
                Assert.That(first.HasExited, Is.False, "first instance must keep running");
            }
        }
        finally
        {
            first.Kill();
            first.WaitForExit(ExitTimeout);
        }
    }
}