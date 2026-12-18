using Darkshot.App;

namespace Darkshot.Tests.App;

public sealed class InstallerHooksTests
{
    [TestCase("--veloapp-install", "0.1.0")]
    [TestCase("--veloapp-updated", "0.1.0")]
    [TestCase("--veloapp-obsolete", "0.1.0")]
    [TestCase("--veloapp-uninstall", "0.1.0")]
    public void IsHook_VelopackHookArgument_ReturnsTrue(string hook, string version)
    {
        Assert.That(InstallerHooks.IsHook([hook, version]), Is.True);
    }

    [TestCase]
    [TestCase("--something-else")]
    [TestCase("0.1.0", "--veloapp-install")]
    public void IsHook_NormalLaunch_ReturnsFalse(params string[] args)
    {
        Assert.That(InstallerHooks.IsHook(args), Is.False);
    }
}