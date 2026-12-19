using Darkshot.Annotations;
using Darkshot.Capture;
using Darkshot.Logging;
using Darkshot.Native;
using Darkshot.Output;
using Darkshot.Overlay;
using Darkshot.Pin;
using Darkshot.Settings;
using System.Diagnostics;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Darkshot.App;

// Routes tray clicks, menu picks and hotkeys to app commands.
internal sealed unsafe class AppController : IDisposable
{
    private const uint TrayCallbackMessage = PInvoke.WM_APP + 1;
    // Posted by the overlay when it finishes, so it is disposed outside its own window procedure.
    private const uint OverlayFinishedMessage = PInvoke.WM_APP + 2;
    // Same reason for pins: wParam is the PinAction, lParam the pin's window handle.
    private const uint PinActionMessage = PInvoke.WM_APP + 3;
    private const uint OptionsClosedMessage = PInvoke.WM_APP + 4;

    private readonly FileLog _log;
    private readonly NativeWindow _window;
    private readonly TrayIcon _tray;
    private readonly HotkeyRegistry _hotkeys;
    private readonly uint _taskbarCreatedMessage;
    private readonly string _settingsPath;
    private readonly Autostart _autostart;
    private readonly AnnotationStyle _style;
    private readonly ColorPicker _colors = new();
    private readonly ImageOutput _output;
    private AppSettings _settings;
    private HashSet<AppCommand> _unavailable; // hotkeys another app holds, already reported
    private OverlayWindow? _overlay;
    private OptionsWindow? _options;
    private readonly List<PinWindow> _pins = [];
    private (OverlayAction Action, Rectangle? Selection) _finished;
    private Rectangle? _lastRegion; // screen coordinates of the last copied or saved selection
    private PinWindow? _editedPin; // hidden while its image is open in the overlay

    public AppController(FileLog log, string trayIconPath, string settingsPath, Autostart autostart)
    {
        _log = log;
        _settingsPath = settingsPath;
        _autostart = autostart;
        fixed (char* name = "TaskbarCreated")
        {
            _taskbarCreatedMessage = PInvoke.RegisterWindowMessage(name);
        }

        var (settings, settingsExist, loadWarning) = SettingsStore.Load(settingsPath);
        if (loadWarning is not null)
        {
            _log.Warning(loadWarning);
        }

        _settings = settings;
        _style = new AnnotationStyle { Color = settings.AnnotationColor, Width = settings.AnnotationWidth };
        _window = new NativeWindow("Darkshot.Main", WindowOptions.Hidden, HandleMessage);
        _tray = new TrayIcon(_window.Handle, trayIconPath, TrayCallbackMessage);
        _hotkeys = new HotkeyRegistry(_window.Handle);
        _output = new ImageOutput(_window.Handle, () => _settings);

        var bindings = _settings.Hotkeys();
        var failed = _hotkeys.RegisterAll(bindings);
        _unavailable = [.. failed];
        var showSnippingHint = !_settings.SnippingHintShown && SnippingToolSetting.PrintScreenOpensSnippingTool();
        var warning = StartupWarnings.Build([.. failed.Select(c => bindings[c])], showSnippingHint);
        if (warning is not null)
        {
            _log.Warning(warning);
        }

        // A missing file means first run: welcome once, and writing the file is what makes it "once".
        var welcome = settingsExist ? null : StartupWarnings.Welcome(bindings);
        if (string.Join(Environment.NewLine, new[] { welcome, warning }.OfType<string>()) is { Length: > 0 } balloon)
        {
            _tray.ShowBalloon("Darkshot", balloon);
        }

        if (showSnippingHint || !settingsExist)
        {
            Persist(_settings with { SnippingHintShown = _settings.SnippingHintShown || showSnippingHint });
        }
    }

    // The open Options window, for the message loop's dialog keys.
    public HWND Dialog => _options?.Handle ?? HWND.Null;

    public void Dispose()
    {
        _overlay?.Dispose();
        _options?.Dispose();
        _pins.ForEach(pin => pin.Dispose());
        _editedPin?.Dispose();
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
                    if (_tray.ShowMenu(TrayMenu.Items(_settings.Hotkeys())) is { } command)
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

        if (msg == OptionsClosedMessage)
        {
            CloseOptions();
            return 0;
        }

        if (msg == PinActionMessage)
        {
            PinAct((PinAction)(int)wParam.Value, lParam.Value);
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
            case AppCommand.Options:
                ShowOptions();
                break;
            default:
                _log.Information($"{command} requested (not implemented yet)");
                break;
        }
    }

    private void StartRegionCapture(Rectangle? preset, RasterImage? paste = null)
    {
        if (_overlay is not null)
        {
            return;
        }

        var clock = Stopwatch.StartNew();
        var capture = CapturedScreen.Capture(CapturedScreen.VirtualScreen(), _settings.IncludeCursor);
        if (paste is not null && preset is { } at)
        {
            capture.Paste(paste, at.Location);
        }

        _overlay = new OverlayWindow(capture, OnOverlayFinished, _style, _colors, _settings.LoupeZoom, _settings.LoupeSize, _settings.ShowLoupe);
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
            if (action == OverlayAction.Save && !Save(image, _overlay.Handle)) // owned by the overlay, which stays up beneath it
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

        ReturnEditedPin(keep: action == OverlayAction.Close);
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
    private bool Save(RasterImage image, HWND dialogOwner = default)
    {
        try
        {
            if (_output.SaveAs(image, dialogOwner) is not { } path)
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
        var pin = new PinWindow(image, imageOnScreen, (p, action) =>
            PInvoke.PostMessage(_window.Handle, PinActionMessage, new WPARAM((nuint)action), new LPARAM((nint)p.Handle.Value)));
        _pins.Add(pin);
        pin.Show();
        _log.Information($"Pinned {image.Width}x{image.Height} at {imageOnScreen} ({_pins.Count} open)");
    }

    private void PinAct(PinAction action, nint handle)
    {
        if (_pins.Find(p => (nint)p.Handle.Value == handle) is not { } pin)
        {
            return;
        }

        switch (action)
        {
            case PinAction.Copy:
                Copy(pin.Snapshot());
                break;
            case PinAction.Save:
                Save(pin.Snapshot());
                break;
            case PinAction.Edit when _overlay is null:
                // Back into the overlay at the same spot, already selected. Hidden, not closed, so that an overlay closed
                // without copying, saving or pinning gives the pin back instead of losing it.
                var image = pin.Snapshot();
                var area = new Rectangle(pin.ImageOnScreen, new Size(image.Width, image.Height));
                _pins.Remove(pin);
                _editedPin = pin;
                pin.Hide();
                PInvoke.DwmFlush(); // let the desktop repaint where the pin was before grabbing it
                StartRegionCapture(area, image);
                break;
            case PinAction.Close:
                ClosePin(pin);
                break;
        }
    }

    private void ReturnEditedPin(bool keep)
    {
        if (_editedPin is not { } pin)
        {
            return;
        }

        _editedPin = null;
        if (keep)
        {
            _pins.Add(pin);
            pin.Show();
        }
        else
        {
            pin.Dispose();
        }
    }

    private void ClosePin(PinWindow pin)
    {
        _pins.Remove(pin);
        pin.Dispose();
        WorkingSet.Trim();
    }

    private void CloseOverlay()
    {
        _overlay?.Dispose();
        _overlay = null;
        RememberStyle();
        WorkingSet.Trim();
    }

    // The colour and width picked in the overlay carry over to the next start.
    private void RememberStyle()
    {
        if (_style.Color != _settings.AnnotationColor || _style.Width != _settings.AnnotationWidth)
        {
            Persist(_settings with { AnnotationColor = _style.Color, AnnotationWidth = _style.Width });
        }
    }

    // Registered hotkeys reach us before any window sees the keys, so while Options is open none are registered:
    // that is what lets a hotkey box record PrintScreen. They come back when it closes.
    private void ShowOptions()
    {
        if (_options is null)
        {
            _hotkeys.UnregisterAll();
            _options = new OptionsWindow(_settings, _autostart.IsEnabled(), ApplyOptions, () => PInvoke.PostMessage(_window.Handle, OptionsClosedMessage, default, default));
        }

        _options.Show();
    }

    private OptionsErrors ApplyOptions(OptionsChoice choice)
    {
        var settings = choice.Settings with
        {
            AnnotationColor = _style.Color,
            AnnotationWidth = _style.Width,
            SnippingHintShown = _settings.SnippingHintShown,
        };
        var bindings = settings.Hotkeys();
        var errors = OptionsRules.Validate(bindings, settings.SaveFolder, settings.FileNamePattern);
        if (errors.Any)
        {
            return errors;
        }

        // FR-H3: a changed binding another app holds is refused here, and the old set stays until it is fixed.
        var taken = OptionsRules.BlockingConflicts(_hotkeys.RegisterAll(bindings), _settings.Hotkeys(), bindings);
        _hotkeys.UnregisterAll();
        if (taken.Count > 0)
        {
            return errors with { Hotkeys = taken.ToDictionary(c => c, _ => "Used by another app") };
        }

        if (Persist(settings) is { } error)
        {
            return errors with { Form = error };
        }

        try
        {
            _autostart.Set(choice.Autostart, Environment.ProcessPath!);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            _log.Error($"Couldn't change autostart: {ex}");
            return errors with { Form = $"Settings saved, but Start with Windows couldn't be changed: {ex.Message}" };
        }

        return errors;
    }

    // Tells the user only about hotkeys that newly became unavailable, so closing Options doesn't nag every time.
    private void RegisterHotkeys()
    {
        var bindings = _settings.Hotkeys();
        var failed = _hotkeys.RegisterAll(bindings);
        if (failed.Any(c => !_unavailable.Contains(c)))
        {
            var warning = StartupWarnings.Build([.. failed.Select(c => bindings[c])], printScreenOpensSnippingTool: false)!;
            _log.Warning(warning);
            _tray.ShowBalloon("Darkshot", warning);
        }

        _unavailable = [.. failed];
    }

    private void CloseOptions()
    {
        _options?.Dispose();
        _options = null;
        RegisterHotkeys();
        WorkingSet.Trim();
    }

    // Returns the reason when the file can't be written; the in-memory settings still change, so the app keeps working.
    private string? Persist(AppSettings settings)
    {
        _settings = settings;
        try
        {
            SettingsStore.Save(_settingsPath, settings);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Error($"Couldn't save settings to {_settingsPath}: {ex}");
            return $"Couldn't save the settings file: {ex.Message}";
        }
    }
}