using Darkshot.Settings;

namespace Darkshot.App;

// Velopack Setup/Update.exe launch the app with --veloapp-install/updated/obsolete/uninstall and wait for it to exit.
// Answering these ourselves instead of via the Velopack SDK keeps the exe ~4 MB smaller.
internal static class InstallerHooks
{
    private const string Prefix = "--veloapp-";

    public static bool IsHook(string[] args) => args.Length > 0 && args[0].StartsWith(Prefix, StringComparison.Ordinal);

    // "Start with Windows" defaults to on (PRD §4.8), but only installs touch the registry, never dev builds.
    // A reinstall or update keeps the user's choice: once Options was saved, a settings file exists.
    // The identity is (re)registered on every install and update so its icon path follows the install folder.
    public static void Handle(string[] args, Autostart autostart, AppIdentity identity, string exePath, bool settingsExist)
    {
        try
        {
            switch (args[0][Prefix.Length..])
            {
                case "install":
                    identity.Register(TrayIconPath(exePath));
                    if (!settingsExist)
                    {
                        autostart.Enable(exePath);
                    }

                    break;
                case "updated":
                    identity.Register(TrayIconPath(exePath));
                    break;
                case "uninstall":
                    autostart.Disable();
                    identity.Unregister();
                    break;
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            // Autostart and the icon are conveniences; they must never make the installer report a failure.
        }
    }

    public static string TrayIconPath(string exePath) => Path.Combine(Path.GetDirectoryName(exePath)!, "tray.ico");
}