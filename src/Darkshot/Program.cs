using Darkshot.App;
using Darkshot.Logging;

namespace Darkshot;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // Must come first: the installer blocks until a hook invocation exits.
        if (InstallerHooks.IsHook(args))
        {
            return 0;
        }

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

        using var app = new AppController(log, Path.Combine(AppContext.BaseDirectory, "tray.ico"));
        MessageLoop.Run();

        log.Information("Darkshot stopped");
        return 0;
    }
}