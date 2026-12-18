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
    public static void Handle(string[] args, Autostart autostart, string exePath, bool settingsExist)
    {
        try
        {
            switch (args[0][Prefix.Length..])
            {
                case "install" when !settingsExist:
                    autostart.Enable(exePath);
                    break;
                case "uninstall":
                    autostart.Disable();
                    break;
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            // Autostart is a convenience; it must never make the installer report a failure.
        }
    }
}