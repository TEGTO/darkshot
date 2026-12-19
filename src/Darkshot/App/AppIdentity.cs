using Microsoft.Win32;
using Windows.Win32;

namespace Darkshot.App;

// Windows 11 draws a notification's header icon from the app's identity, not from the balloon. Left implicit, the
// process took the Velopack shortcut's identity, whose header icon came out colour-inverted; an explicit ID registered
// with our own icon shows it right.
internal sealed class AppIdentity(string id = AppIdentity.Id)
{
    public const string Id = "Darkshot";
    private const string ClassesKey = @"Software\Classes\AppUserModelId\";

    public string? IconPath
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(ClassesKey + id);
            return key?.GetValue("IconUri") as string;
        }
    }

    public void Register(string iconPath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(ClassesKey + id);
        key.SetValue("DisplayName", "Darkshot");
        key.SetValue("IconUri", iconPath);
    }

    public void Unregister() => Registry.CurrentUser.DeleteSubKeyTree(ClassesKey + id, throwOnMissingSubKey: false);

    public void Apply() => PInvoke.SetCurrentProcessExplicitAppUserModelID(id);
}