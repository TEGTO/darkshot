using System.Runtime.InteropServices;

namespace Darkshot.Integration.Tests;

// The app is per-monitor DPI aware through its manifest; the test host is not. Match the app before any window is
// made, or Windows scales test windows and virtualizes their coordinates on scaled displays.
[SetUpFixture]
public sealed partial class DpiAwareness
{
    private const nint PerMonitorAwareV2 = -4;

    [OneTimeSetUp]
    public void MatchTheApp() => SetProcessDpiAwarenessContext(PerMonitorAwareV2);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetProcessDpiAwarenessContext(nint context);
}