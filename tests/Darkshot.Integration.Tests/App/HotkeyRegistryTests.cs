using Darkshot.App;
using Darkshot.Native;

namespace Darkshot.Integration.Tests.App;

// Uses Ctrl+Alt+Shift+Win+F2x: real system-wide registrations, so pick combos nothing else plausibly owns.
[NonParallelizable]
public sealed class HotkeyRegistryTests
{
    private static readonly Hotkey Unusual = new(HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift | HotkeyModifiers.Win, 0x85);

    private NativeWindow _window = null!;

    [SetUp]
    public void SetUp() => _window = new NativeWindow($"Darkshot.Tests.{Guid.NewGuid():N}", WindowOptions.Hidden, static (_, _, _) => null);

    [TearDown]
    public void TearDown() => _window.Dispose();

    [Test]
    public void Register_FreeCombo_Succeeds()
    {
        using var registry = new HotkeyRegistry(_window.Handle);

        Assert.That(registry.Register(AppCommand.CaptureRegion, Unusual), Is.True);
    }

    [Test]
    public void Register_ComboAlreadyTaken_Fails()
    {
        using var owner = new HotkeyRegistry(_window.Handle);
        using var other = new HotkeyRegistry(_window.Handle);
        owner.Register(AppCommand.CaptureRegion, Unusual);

        Assert.That(other.Register(AppCommand.CaptureFullscreen, Unusual), Is.False);
    }

    [Test]
    public void Dispose_ReleasesCombo_SoItCanBeRegisteredAgain()
    {
        using (var first = new HotkeyRegistry(_window.Handle))
        {
            first.Register(AppCommand.CaptureRegion, Unusual);
        }

        using var second = new HotkeyRegistry(_window.Handle);
        Assert.That(second.Register(AppCommand.CaptureRegion, Unusual), Is.True);
    }
}