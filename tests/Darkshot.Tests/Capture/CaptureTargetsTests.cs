using System.Drawing;
using Darkshot.Capture;

namespace Darkshot.Tests.Capture;

public sealed class CaptureTargetsTests
{
    // Two monitors, the second left of the primary: negative virtual-screen coordinates.
    private static readonly Rectangle Primary = new(0, 0, 1920, 1080);
    private static readonly Rectangle Left = new(-2560, -200, 2560, 1440);
    private static readonly Rectangle Virtual = Rectangle.Union(Primary, Left);

    [Test]
    public void Fullscreen_Default_IsMonitorUnderCursor()
    {
        Assert.That(CaptureTargets.Fullscreen(allMonitors: false, Virtual, Left), Is.EqualTo(Left));
    }

    [Test]
    public void Fullscreen_AllMonitors_IsVirtualScreen()
    {
        Assert.That(CaptureTargets.Fullscreen(allMonitors: true, Virtual, Left), Is.EqualTo(Virtual));
    }

    [Test]
    public void Window_Normal_IsItsFrame()
    {
        var window = new ForegroundWindow("Notepad", new Rectangle(-500, 100, 900, 600), Maximized: false, Left);

        Assert.That(CaptureTargets.Window(window, Virtual), Is.EqualTo(new Rectangle(-500, 100, 900, 600)), "spanning two monitors is fine");
    }

    [Test]
    public void Window_PartlyOffScreen_IsClippedToVirtualScreen()
    {
        var window = new ForegroundWindow("Notepad", new Rectangle(1800, 1000, 400, 300), Maximized: false, Primary);

        Assert.That(CaptureTargets.Window(window, Virtual), Is.EqualTo(Rectangle.FromLTRB(1800, 1000, 1920, 1240)), "the virtual screen reaches y=1240 via the left monitor");
    }

    [Test]
    public void Window_Maximized_IsClippedToItsMonitorWorkArea()
    {
        var workArea = Rectangle.FromLTRB(0, 0, 1920, 1032);
        var window = new ForegroundWindow("Chrome_WidgetWin_1", Rectangle.FromLTRB(-8, -8, 1928, 1040), Maximized: true, workArea);

        Assert.That(CaptureTargets.Window(window, Virtual), Is.EqualTo(workArea));
    }

    [TestCase("Progman")]
    [TestCase("WorkerW")]
    [TestCase("Shell_TrayWnd")]
    [TestCase("Shell_SecondaryTrayWnd")]
    public void Window_DesktopOrTaskbar_IsNull(string className)
    {
        var window = new ForegroundWindow(className, Primary, Maximized: false, Primary);

        Assert.That(CaptureTargets.Window(window, Virtual), Is.Null);
    }

    [Test]
    public void Window_NoneOrOffScreen_IsNull()
    {
        var offScreen = new ForegroundWindow("Notepad", new Rectangle(5000, 5000, 100, 100), Maximized: false, Primary);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CaptureTargets.Window(null, Virtual), Is.Null);
            Assert.That(CaptureTargets.Window(offScreen, Virtual), Is.Null);
        }
    }

    [Test]
    public void Repeat_NoPrevious_IsNull()
    {
        Assert.That(CaptureTargets.Repeat(null, Virtual), Is.Null);
    }

    [Test]
    public void Repeat_MonitorRemoved_ClipsOrDrops()
    {
        var onLeft = new Rectangle(-300, 0, 600, 400);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CaptureTargets.Repeat(onLeft, Primary), Is.EqualTo(new Rectangle(0, 0, 300, 400)), "partly still visible");
            Assert.That(CaptureTargets.Repeat(new Rectangle(-1000, 0, 200, 200), Primary), Is.Null, "entirely gone");
        }
    }
}