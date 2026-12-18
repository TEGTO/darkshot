namespace Darkshot.App;

// Velopack Setup/Update.exe launch the app with --veloapp-install/updated/obsolete/uninstall and wait for it to exit.
// Answering these ourselves instead of via the Velopack SDK keeps the exe ~4 MB smaller.
internal static class InstallerHooks
{
    private const string Prefix = "--veloapp-";

    public static bool IsHook(string[] args) => args.Length > 0 && args[0].StartsWith(Prefix, StringComparison.Ordinal);
}