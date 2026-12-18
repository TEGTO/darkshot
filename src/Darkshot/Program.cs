using Darkshot.App;
using Darkshot.Logging;
using Velopack;

namespace Darkshot;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        // Must run first: handles Velopack install/uninstall hooks and exits early when invoked by the installer.
        VelopackApp.Build().Run();

        using var instance = new Mutex(initiallyOwned: true, SingleInstance.MutexName, out var isFirst);
        if (!isFirst)
        {
            return 0;
        }

#if DEBUG
        var log = FileLog.Create(AppPaths.LogDirectory, LogLevel.Information, DateTime.Now);
#else
        var log = FileLog.Create(AppPaths.LogDirectory, LogLevel.Warning, DateTime.Now);
#endif
        log.Information("Darkshot started");

        using var tray = new TrayIcon(Path.Combine(AppContext.BaseDirectory, "tray.ico"));
        MessageLoop.Run();

        log.Information("Darkshot stopped");
        return 0;
    }
}