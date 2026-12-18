using System.Diagnostics;
using System.Drawing;
using Darkshot.Capture;
using Darkshot.Logging;
using Darkshot.Native;
using Darkshot.Overlay;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Darkshot.App;

// Routes tray clicks, menu picks and hotkeys to app commands.
internal sealed unsafe class AppController : IDisposable
{
    private const uint TrayCallbackMessage = PInvoke.WM_APP + 1;
    // Posted by the overlay when it finishes, so it is disposed outside its own window procedure.
    private const uint OverlayFinishedMessage = PInvoke.WM_APP + 2;

    private readonly FileLog _log;
    private readonly NativeWindow _window;
    private readonly TrayIcon _tray;
    private readonly HotkeyRegistry _hotkeys;
    private readonly uint _taskbarCreatedMessage;
    private OverlayWindow? _overlay;

    public AppController(FileLog log, string trayIconPath)
    {
        _log = log;
        fixed (char* name = "TaskbarCreated")
        {
            _taskbarCreatedMessage = PInvoke.RegisterWindowMessage(name);
        }

        _window = new NativeWindow("Darkshot.Main", WindowOptions.Hidden, HandleMessage);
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
        _overlay?.Dispose();
        _hotkeys.Dispose();
        _tray.Dispose();
        _window.Dispose();
    }

    private nint? HandleMessage(uint msg, WPARAM wParam, LPARAM lParam)
    {
        if (msg == TrayCallbackMessage)
        {
            switch ((uint)lParam.Value)
            {
                case PInvoke.WM_LBUTTONUP:
                    Execute(AppCommand.CaptureRegion);
                    return 0;
                case PInvoke.WM_RBUTTONUP:
                    if (_tray.ShowMenu(TrayMenu.Items(HotkeyDefaults.Bindings)) is { } command)
                    {
                        Execute(command);
                    }

                    return 0;
                default:
                    return null;
            }
        }

        if (msg == PInvoke.WM_HOTKEY)
        {
            Execute((AppCommand)(int)wParam.Value);
            return 0;
        }

        if (msg == OverlayFinishedMessage)
        {
            CloseOverlay();
            return 0;
        }

        if (msg == _taskbarCreatedMessage)
        {
            _tray.Add();
            return 0;
        }

        return null;
    }

    private void Execute(AppCommand command)
    {
        switch (command)
        {
            case AppCommand.Exit:
                PInvoke.PostQuitMessage(0);
                break;
            case AppCommand.CaptureRegion:
                StartRegionCapture();
                break;
            default:
                _log.Information($"{command} requested (not implemented yet)");
                break;
        }
    }

    private void StartRegionCapture()
    {
        if (_overlay is not null)
        {
            return;
        }

        var clock = Stopwatch.StartNew();
        var capture = CapturedScreen.Capture(CapturedScreen.VirtualScreen());
        _overlay = new OverlayWindow(capture, OnOverlayFinished);
        _overlay.Show();
        _log.Information($"Region overlay shown in {clock.ElapsedMilliseconds} ms ({capture.ScreenBounds.Width}x{capture.ScreenBounds.Height})");
    }

    private void OnOverlayFinished(OverlayAction action, Rectangle? selection)
    {
        _log.Information($"Overlay finished: {action} {selection}");
        PInvoke.PostMessage(_window.Handle, OverlayFinishedMessage, default, default);
    }

    private void CloseOverlay()
    {
        _overlay?.Dispose();
        _overlay = null;
        WorkingSet.Trim();
    }
}