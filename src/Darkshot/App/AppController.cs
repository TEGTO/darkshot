using Darkshot.Logging;
using Darkshot.Native;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Darkshot.App;

// Routes tray clicks, menu picks and hotkeys to app commands.
internal sealed unsafe class AppController : IDisposable
{
    private const uint TrayCallbackMessage = PInvoke.WM_APP + 1;

    private readonly FileLog _log;
    private readonly HiddenWindow _window;
    private readonly TrayIcon _tray;
    private readonly HotkeyRegistry _hotkeys;
    private readonly uint _taskbarCreatedMessage;

    public AppController(FileLog log, string trayIconPath)
    {
        _log = log;
        fixed (char* name = "TaskbarCreated")
        {
            _taskbarCreatedMessage = PInvoke.RegisterWindowMessage(name);
        }

        _window = new HiddenWindow("Darkshot.Main", HandleMessage);
        _tray = new TrayIcon(_window.Handle, trayIconPath, TrayCallbackMessage);
        _hotkeys = new HotkeyRegistry(_window.Handle);

        var failed = HotkeyDefaults.Bindings.Where(b => !_hotkeys.Register(b.Key, b.Value)).Select(b => b.Value).ToList();
        var warning = StartupWarnings.Build(failed, SnippingToolSetting.PrintScreenOpensSnippingTool());
        if (warning is not null)
        {
            _log.Warning(warning);
            _tray.ShowBalloon("Darkshot", warning);
        }
    }

    public void Dispose()
    {
        _hotkeys.Dispose();
        _tray.Dispose();
        _window.Dispose();
    }

    private bool HandleMessage(uint msg, WPARAM wParam, LPARAM lParam)
    {
        if (msg == TrayCallbackMessage)
        {
            switch ((uint)lParam.Value)
            {
                case PInvoke.WM_LBUTTONUP:
                    Execute(AppCommand.CaptureRegion);
                    return true;
                case PInvoke.WM_RBUTTONUP:
                    if (_tray.ShowMenu(TrayMenu.Items(HotkeyDefaults.Bindings)) is { } command)
                    {
                        Execute(command);
                    }

                    return true;
                default:
                    return false;
            }
        }

        if (msg == PInvoke.WM_HOTKEY)
        {
            Execute((AppCommand)(int)wParam.Value);
            return true;
        }

        if (msg == _taskbarCreatedMessage)
        {
            _tray.Add();
            return true;
        }

        return false;
    }

    private void Execute(AppCommand command)
    {
        if (command == AppCommand.Exit)
        {
            PInvoke.PostQuitMessage(0);
            return;
        }

        _log.Information($"{command} requested (not implemented yet)");
    }
}