using System.Diagnostics;
using System.Drawing;
using Darkshot.Annotations;
using Darkshot.Capture;
using Darkshot.Logging;
using Darkshot.Native;
using Darkshot.Output;
using Darkshot.Overlay;
using Darkshot.Pin;
using Darkshot.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Darkshot.App;

// Routes tray clicks, menu picks and hotkeys to app commands.
internal sealed unsafe class AppController : IDisposable
{
    private const uint TrayCallbackMessage = PInvoke.WM_APP + 1;
    // Posted by the overlay when it finishes, so it is disposed outside its own window procedure.
    private const uint OverlayFinishedMessage = PInvoke.WM_APP + 2;
    // Same reason for pins; lParam is the closed pin's window handle.
    private const uint PinClosedMessage = PInvoke.WM_APP + 3;

    private readonly FileLog _log;
    private readonly NativeWindow _window;
    private readonly TrayIcon _tray;
    private readonly HotkeyRegistry _hotkeys;
    private readonly uint _taskbarCreatedMessage;
    private readonly AppSettings _settings = new();
    private readonly AnnotationStyle _style = new();
    private readonly ColorPicker _colors = new();
    private readonly ImageOutput _output;
    private OverlayWindow? _overlay;
    private readonly List<PinWindow> _pins = [];
    private (OverlayAction Action, Rectangle? Selection) _finished;
    private Rectangle? _lastRegion; // screen coordinates of the last copied or saved selection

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
        _output = new ImageOutput(_window.Handle, () => _settings);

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
        _pins.ForEach(pin => pin.Dispose());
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
            CompleteOverlay();
            return 0;
        }

        if (msg == PinClosedMessage)
        {
            ClosePin(lParam.Value);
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
                StartRegionCapture(preset: null);
                break;
            case AppCommand.RepeatRegion:
                StartRegionCapture(CaptureTargets.Repeat(_lastRegion, CapturedScreen.VirtualScreen()));
                break;
            case AppCommand.CaptureFullscreen:
                InstantCapture(command, FullscreenBounds());
                break;
            case AppCommand.CaptureWindow:
                // Desktop or taskbar in front: fall back to the monitor, like a fullscreen capture.
                InstantCapture(command, CaptureTargets.Window(ScreenGrab.Foreground(), CapturedScreen.VirtualScreen()) ?? FullscreenBounds());
                break;
            default:
                _log.Information($"{command} requested (not implemented yet)");
                break;
        }
    }

    private void StartRegionCapture(Rectangle? preset)
    {
        if (_overlay is not null)
        {
            return;
        }

        var clock = Stopwatch.StartNew();
        var capture = CapturedScreen.Capture(CapturedScreen.VirtualScreen(), _settings.IncludeCursor);
        _overlay = new OverlayWindow(capture, OnOverlayFinished, _style, _colors);
        if (preset is { } region)
        {
            _overlay.Preselect(region);
        }

        _overlay.Show();
        _log.Information($"Region overlay shown in {clock.ElapsedMilliseconds} ms ({capture.ScreenBounds.Width}x{capture.ScreenBounds.Height})");
    }

    private void OnOverlayFinished(OverlayAction action, Rectangle? selection)
    {
        _finished = (action, selection);
        PInvoke.PostMessage(_window.Handle, OverlayFinishedMessage, default, default);
    }

    // Fullscreen and window captures skip the overlay: straight to the clipboard (and auto-save if enabled).
    private void InstantCapture(AppCommand command, Rectangle bounds)
    {
        if (_overlay is not null)
        {
            return;
        }

        var clock = Stopwatch.StartNew();
        Copy(ScreenGrab.Grab(bounds, _settings.IncludeCursor));
        WorkingSet.Trim();
        _log.Information($"{command} {bounds} done in {clock.ElapsedMilliseconds} ms");
    }

    private Rectangle FullscreenBounds() =>
        CaptureTargets.Fullscreen(_settings.FullscreenAllMonitors, CapturedScreen.VirtualScreen(), ScreenGrab.MonitorAt(ScreenGrab.CursorPosition()));

    private void CompleteOverlay()
    {
        if (_overlay is null)
        {
            return;
        }

        var (action, selection) = _finished;
        if (selection is { } area && action is OverlayAction.Copy or OverlayAction.Save or OverlayAction.Pin)
        {
            var image = _overlay.Crop(area);
            _lastRegion = area with { X = area.X + _overlay.ScreenBounds.X, Y = area.Y + _overlay.ScreenBounds.Y };
            if (action == OverlayAction.Save && !Save(image))
            {
                _overlay.Resume(); // Save dialog cancelled: back to the selection, like Lightshot
                return;
            }

            if (action == OverlayAction.Copy)
            {
                Copy(image);
            }

            if (action == OverlayAction.Pin)
            {
                OpenPin(image, _lastRegion!.Value.Location);
            }
        }

        CloseOverlay();
    }

    private void Copy(RasterImage image)
    {
        try
        {
            var autoSaved = _output.Copy(image);
            _log.Information($"Copied {image.Width}x{image.Height}{(autoSaved is null ? string.Empty : $", auto-saved to {autoSaved}")}");
        }
        catch (Exception ex) when (IsOutputFailure(ex))
        {
            Report("Couldn't copy the screenshot", ex);
        }
    }

    // Returns false only when the user cancelled the dialog.
    private bool Save(RasterImage image)
    {
        try
        {
            if (_output.SaveAs(image) is not { } path)
            {
                return false;
            }

            _log.Information($"Saved {image.Width}x{image.Height} to {path}");
        }
        catch (Exception ex) when (IsOutputFailure(ex))
        {
            // PRD: a failed save must not lose the shot, so it still lands on the clipboard.
            Report("Couldn't save the screenshot; it was copied to the clipboard instead", ex);
            Copy(image);
        }

        return true;
    }

    private static bool IsOutputFailure(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException;

    private void Report(string what, Exception ex)
    {
        _log.Error($"{what}: {ex}");
        _tray.ShowBalloon("Darkshot", $"{what}. {ex.Message}");
    }

    private void OpenPin(RasterImage image, Point imageOnScreen)
    {
        var pin = new PinWindow(image, imageOnScreen, closed => PInvoke.PostMessage(_window.Handle, PinClosedMessage, default, new LPARAM((nint)closed.Handle.Value)));
        _pins.Add(pin);
        pin.Show();
        _log.Information($"Pinned {image.Width}x{image.Height} at {imageOnScreen} ({_pins.Count} open)");
    }

    private void ClosePin(nint handle)
    {
        var pin = _pins.Find(p => (nint)p.Handle.Value == handle);
        if (pin is null)
        {
            return;
        }

        _pins.Remove(pin);
        pin.Dispose();
        WorkingSet.Trim();
    }

    private void CloseOverlay()
    {
        _overlay?.Dispose();
        _overlay = null;
        WorkingSet.Trim();
    }
}