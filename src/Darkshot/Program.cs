using Darkshot.App;
using Darkshot.Logging;
using Darkshot.Settings;

namespace Darkshot;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // Must come first: the installer blocks until a hook invocation exits.
        if (InstallerHooks.IsHook(args))
        {
            InstallerHooks.Handle(args, new Autostart(), new AppIdentity(), Environment.ProcessPath!, File.Exists(SettingsStore.DefaultPath));
            return 0;
        }

        using var instance = new Mutex(initiallyOwned: true, SingleInstance.MutexName, out var isFirst);
        if (!isFirst)
        {
            return 0;
        }

        new AppIdentity().Apply(); // before the tray icon exists, so its notifications carry the identity

#if DEBUG
        var log = FileLog.Create(AppPaths.LogDirectory, LogLevel.Information, DateTime.Now);
#else
        var log = FileLog.Create(AppPaths.LogDirectory, LogLevel.Warning, DateTime.Now);
#endif
        log.Information("Darkshot started");

        using var app = new AppController(log, Path.Combine(AppContext.BaseDirectory, "tray.ico"), SettingsStore.DefaultPath, new Autostart());
        MessageLoop.Run(() => app.Dialog);

        log.Information("Darkshot stopped");
        return 0;
    }
}