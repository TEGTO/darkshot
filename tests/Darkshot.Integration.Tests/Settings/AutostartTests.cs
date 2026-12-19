using Darkshot.App;
using Darkshot.Settings;
using Microsoft.Win32;

namespace Darkshot.Integration.Tests.Settings;

// Real HKCU keys, under test-only names so the installed app's own entries are never touched.
[NonParallelizable]
public sealed class AutostartTests
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ExePath = @"C:\Program Files\Darkshot Test\Darkshot.exe";
    private const string Install = "--veloapp-install";
    private readonly Autostart _autostart = new("Darkshot.IntegrationTests");
    private readonly AppIdentity _identity = new("Darkshot.IntegrationTests");

    [TearDown]
    public void TearDown()
    {
        _autostart.Disable();
        _identity.Unregister();
    }

    [TestCase("--veloapp-install")]
    [TestCase("--veloapp-updated")]
    public void Handle_InstallOrUpdate_RegistersTrayIconBesideExe(string hook)
    {
        InstallerHooks.Handle([hook], _autostart, _identity, ExePath, settingsExist: true);

        Assert.That(_identity.IconPath, Is.EqualTo(@"C:\Program Files\Darkshot Test\tray.ico"));
    }

    [Test]
    public void Handle_Uninstall_RemovesIdentity()
    {
        _identity.Register(@"C:\x\tray.ico");

        InstallerHooks.Handle(["--veloapp-uninstall"], _autostart, _identity, ExePath, settingsExist: true);

        Assert.That(_identity.IconPath, Is.Null);
    }

    [Test]
    public void Enable_WritesQuotedPath()
    {
        _autostart.Enable(ExePath);

        using var key = Registry.CurrentUser.OpenSubKey(RunKey)!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_autostart.IsEnabled(), Is.True);
            Assert.That(key.GetValue("Darkshot.IntegrationTests"), Is.EqualTo($"\"{ExePath}\""));
        }
    }

    [Test]
    public void Disable_RemovesValue_AndToleratesMissingValue()
    {
        _autostart.Enable(ExePath);

        _autostart.Disable();
        _autostart.Disable();

        Assert.That(_autostart.IsEnabled(), Is.False);
    }

    [TestCase(false, true)]
    [TestCase(true, false)]
    public void Handle_Install_EnablesOnlyOnFirstInstall(bool settingsExist, bool enabled)
    {
        InstallerHooks.Handle([Install], _autostart, _identity, ExePath, settingsExist);

        Assert.That(_autostart.IsEnabled(), Is.EqualTo(enabled));
    }

    [Test]
    public void Handle_Uninstall_Disables()
    {
        _autostart.Enable(ExePath);

        InstallerHooks.Handle(["--veloapp-uninstall"], _autostart, _identity, ExePath, settingsExist: true);

        Assert.That(_autostart.IsEnabled(), Is.False);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Set_Choice_EnablesOrDisables(bool enabled)
    {
        _autostart.Set(!enabled, ExePath);

        _autostart.Set(enabled, ExePath);

        Assert.That(_autostart.IsEnabled(), Is.EqualTo(enabled));
    }

    [TestCase("--veloapp-updated")]
    [TestCase("--veloapp-obsolete")]
    public void Handle_Update_KeepsUserChoice(string hook)
    {
        InstallerHooks.Handle([hook], _autostart, _identity, ExePath, settingsExist: false);

        Assert.That(_autostart.IsEnabled(), Is.False);
    }
}