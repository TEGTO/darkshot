using Darkshot.App;
using Darkshot.Capture;
using Darkshot.Native;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Darkshot.Settings;

internal sealed record OptionsChoice(AppSettings Settings, bool Autostart);

// The one Options window (PRD §4.8): standard controls, laid out in code, applied on OK, discarded on Cancel.
internal sealed unsafe class OptionsWindow : IDisposable
{
    public delegate OptionsErrors ApplyHandler(OptionsChoice choice);

    private const int IdOk = 1;
    private const int IdCancel = 2;
    private const int IdBrowse = 10;
    private const int IdFormat = 11;
    private const int IdLoupe = 12;
    private const int IdQuality = 13;
    private const uint EmSetSel = 0x00B1;
    private const uint EmLimitText = 0x00C5;
    private const uint EnChange = 0x0300;
    private const int IdHotkeyChecks = 20; // + row index
    private const uint ErrorRed = 0x002020C8; // COLORREF #C82020

    private static readonly (AppCommand Command, string Label)[] HotkeyRows =
    [
        (AppCommand.CaptureRegion, "Capture region"),
        (AppCommand.CaptureFullscreen, "Capture fullscreen"),
        (AppCommand.CaptureWindow, "Capture window"),
        (AppCommand.RepeatRegion, "Repeat last region"),
    ];

    private static readonly string[] FormatNames = ["PNG", "JPEG", "BMP"];
    private static readonly int[] LoupeSizeValues = [.. OptionsRules.LoupeSizes.Select(s => s.Size)];

    private readonly ApplyHandler _apply;
    private readonly Action _closed;
    private readonly NativeWindow _window;
    private readonly HINSTANCE _instance;
    private readonly HFONT _font;
    private readonly HFONT _bold;
    private readonly HBRUSH _background;
    private readonly AppSettings _initial;
    private readonly Dictionary<AppCommand, HotkeyBox> _hotkeys = [];
    private readonly Dictionary<AppCommand, HWND> _hotkeyChecks = [];
    private readonly Dictionary<AppCommand, HWND> _hotkeyErrors = [];
    private readonly HWND _format;
    private readonly HWND _quality;
    private readonly HWND _folder;
    private readonly HWND _pattern;
    private readonly HWND _autoSave;
    private readonly HWND _cursor;
    private readonly HWND _loupe;
    private readonly HWND _loupeZoom;
    private readonly HWND _loupeSize;
    private readonly HWND _allMonitors;
    private readonly HWND _autostart;
    private readonly HWND _formError;
    private readonly HWND _version;
    private readonly uint _dpi;
    private bool _closing;
    private bool _disposed;

    public OptionsWindow(AppSettings settings, bool autostart, ApplyHandler apply, Action closed)
    {
        _initial = settings;
        _apply = apply;
        _closed = closed;
        _instance = new HINSTANCE(PInvoke.GetModuleHandle(default(PCWSTR)).Value);
        _background = PInvoke.GetSysColorBrush(SYS_COLOR_INDEX.COLOR_WINDOW);

        var style = WINDOW_STYLE.WS_CAPTION | WINDOW_STYLE.WS_SYSMENU;
        var exStyle = WINDOW_EX_STYLE.WS_EX_CONTROLPARENT | WINDOW_EX_STYLE.WS_EX_DLGMODALFRAME;
        _window = new NativeWindow("Darkshot.Options", new WindowOptions(0, exStyle, style, Background: (nint)SYS_COLOR_INDEX.COLOR_WINDOW + 1), HandleMessage);
        PInvoke.SetWindowText(_window.Handle, "Darkshot options");

        _dpi = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 14393) ? PInvoke.GetDpiForWindow(_window.Handle) : 96u;
        _font = Font(400);
        _bold = Font(600);

        // Layout in 96-DPI units, scaled once.
        const int margin = 16, row = 30, label = 150, field = 230, gap = 8, browse = 90, hotkeyField = 160;
        var width = margin + label + gap + field + gap + browse + margin;
        var x = margin + label + gap;
        var y = margin;

        Section("Hotkeys", y);
        y += row;
        var bindings = settings.Hotkeys();
        foreach (var (index, (command, text)) in HotkeyRows.Index())
        {
            // Unticked keeps its combination greyed out; one that was never set shows the default, ready to tick.
            var bound = bindings.TryGetValue(command, out var hotkey);
            _hotkeyChecks[command] = Check(text, bound, margin, y, label, IdHotkeyChecks + index);
            _hotkeys[command] = new HotkeyBox(_window.Handle, Scale(new Rectangle(x, y, hotkeyField, 24)), _font, bound ? hotkey : HotkeyDefaults.Bindings[command]);
            PInvoke.EnableWindow(_hotkeys[command].Handle, bound);
            _hotkeyErrors[command] = Child("STATIC", string.Empty, 0, new Rectangle(x + hotkeyField + gap, y, field + browse - hotkeyField, 24), extra: (WINDOW_STYLE)0x200);
            y += row;
        }

        y += 6;

        Section("Saving", y);
        y += row;
        Label("Format", margin, y, label);
        _format = Combo(FormatNames, (int)settings.Format, new Rectangle(x, y, 90, 200), IdFormat);
        Label("JPEG quality", x + 90 + (gap * 2), y, 90);
        _quality = Edit(settings.JpegQuality.ToString(System.Globalization.CultureInfo.InvariantCulture), new Rectangle(x + 190 + (gap * 2), y, 48, 24), (WINDOW_STYLE)0x2000, IdQuality);
        PInvoke.SendMessage(_quality, EmLimitText, 3, 0); // digits only (ES_NUMBER), at most "100"
        y += row;
        Label("Save folder", margin, y, label);
        _folder = Edit(settings.SaveFolder, new Rectangle(x, y, field, 24));
        Child("BUTTON", "Browse…", WINDOW_STYLE.WS_TABSTOP, new Rectangle(x + field + gap, y - 1, browse, 26), IdBrowse);
        y += row;
        Label("File name", margin, y, label);
        _pattern = Edit(settings.FileNamePattern, new Rectangle(x, y, field, 24));
        y += row;
        Hint("{yyyy} {MM} {dd} {HH} {mm} {ss}, {n} = counter", x, y, field + gap + browse);
        y += row;
        _autoSave = Check("Also save every copied screenshot to the save folder", settings.AutoSaveOnCopy, margin, y, width - (2 * margin));
        y += row + 6;

        Section("Capture", y);
        y += row;
        _loupe = Check("Magnifier", settings.ShowLoupe, margin, y, label, IdLoupe);
        _loupeZoom = Combo(OptionsRules.LoupeZooms.Select(z => $"{z}×"), OptionsRules.NearestIndex(OptionsRules.LoupeZooms, settings.LoupeZoom), new Rectangle(x, y, 70, 200));
        _loupeSize = Combo(OptionsRules.LoupeSizes.Select(s => s.Name), OptionsRules.NearestIndex(LoupeSizeValues, settings.LoupeSize), new Rectangle(x + 70 + gap, y, 100, 200));
        y += row;
        _cursor = Check("Include the mouse cursor", settings.IncludeCursor, margin, y, width - (2 * margin));
        y += row;
        _allMonitors = Check("Fullscreen capture takes all monitors", settings.FullscreenAllMonitors, margin, y, width - (2 * margin));
        y += row;
        _autostart = Check("Start with Windows", autostart, margin, y, width - (2 * margin));
        y += row + 6;

        _formError = Child("STATIC", string.Empty, 0, new Rectangle(margin, y, width - (2 * margin), 20));
        y += 26;
        _version = Child("STATIC", $"Version {typeof(OptionsWindow).Assembly.GetName().Version!.ToString(3)}", 0, new Rectangle(margin, y, width - (2 * margin) - (2 * browse) - gap, 28), extra: (WINDOW_STYLE)0x200);
        Child("BUTTON", "OK", WINDOW_STYLE.WS_TABSTOP | (WINDOW_STYLE)0x0001, new Rectangle(width - margin - (2 * browse) - gap, y, browse, 28), IdOk);
        Child("BUTTON", "Cancel", WINDOW_STYLE.WS_TABSTOP, new Rectangle(width - margin - browse, y, browse, 28), IdCancel);
        y += 28 + margin;

        UpdateQualityEnabled();
        UpdateLoupeEnabled();
        Place(Scale(new Size(width, y)), style, exStyle);
    }

    public HWND Handle => _window.Handle;

    internal HWND QualityBox => _quality;

    internal HotkeyBox HotkeyBoxFor(AppCommand command) => _hotkeys[command];

    internal HWND HotkeyCheckFor(AppCommand command) => _hotkeyChecks[command];

    internal string HotkeyError(AppCommand command) => Text(_hotkeyErrors[command]);

    internal string FormError => Text(_formError);

    public void Show()
    {
        PInvoke.ShowWindow(_window.Handle, SHOW_WINDOW_CMD.SW_SHOW);
        PInvoke.SetForegroundWindow(_window.Handle);
    }

    // What OK would submit right now; exposed so tests can drive the form without clicking.
    internal OptionsChoice Read()
    {
        var hotkeys = _hotkeys.Where(h => IsChecked(_hotkeyChecks[h.Key])).ToDictionary(h => h.Key, h => h.Value.Value);
        var format = Selected(_format);
        var settings = _initial.WithHotkeys(hotkeys) with
        {
            Format = format is >= 0 and < 3 ? (ImageFormat)format : _initial.Format,
            JpegQuality = int.TryParse(Text(_quality), out var quality) ? Math.Clamp(quality, AppSettings.MinJpegQuality, AppSettings.MaxJpegQuality) : _initial.JpegQuality,
            SaveFolder = Text(_folder).Trim(),
            FileNamePattern = Text(_pattern),
            AutoSaveOnCopy = IsChecked(_autoSave),
            IncludeCursor = IsChecked(_cursor),
            FullscreenAllMonitors = IsChecked(_allMonitors),
            ShowLoupe = IsChecked(_loupe),
            LoupeZoom = OptionsRules.Picked(OptionsRules.LoupeZooms, Selected(_loupeZoom), _initial.LoupeZoom),
            LoupeSize = OptionsRules.Picked(LoupeSizeValues, Selected(_loupeSize), _initial.LoupeSize),
        };
        return new OptionsChoice(settings, IsChecked(_autostart));
    }

    internal void Ok()
    {
        var errors = _apply(Read());
        foreach (var (command, error) in _hotkeyErrors)
        {
            PInvoke.SetWindowText(error, errors.Hotkeys.GetValueOrDefault(command) ?? string.Empty);
        }

        PInvoke.SetWindowText(_formError, errors.Form ?? string.Empty);
        if (!errors.Any)
        {
            Close();
        }
    }

    internal void Close()
    {
        if (_closing)
        {
            return;
        }

        _closing = true;
        PInvoke.ShowWindow(_window.Handle, SHOW_WINDOW_CMD.SW_HIDE);
        _closed();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var box in _hotkeys.Values)
        {
            box.Dispose();
        }

        _window.Dispose();
        PInvoke.DeleteObject(new HGDIOBJ(_font.Value));
        PInvoke.DeleteObject(new HGDIOBJ(_bold.Value));
    }

    private static int Selected(HWND combo) => (int)PInvoke.SendMessage(combo, PInvoke.CB_GETCURSEL, 0, 0).Value;

    private static bool IsChecked(HWND check) => PInvoke.SendMessage(check, PInvoke.BM_GETCHECK, 0, 0).Value == (nint)DLG_BUTTON_CHECK_STATE.BST_CHECKED;

    private static string Text(HWND control)
    {
        var length = PInvoke.GetWindowTextLength(control);
        Span<char> buffer = new char[length + 1];
        return new string(buffer[..PInvoke.GetWindowText(control, buffer)]);
    }

    private nint? HandleMessage(uint msg, WPARAM wParam, LPARAM lParam)
    {
        switch (msg)
        {
            case PInvoke.WM_COMMAND:
                OnCommand((int)(wParam.Value & 0xFFFF), (int)((wParam.Value >> 16) & 0xFFFF));
                return 0;
            case PInvoke.WM_CTLCOLORSTATIC:
                // Labels and checkboxes on the window background, error lines in red, the version in gray.
                var dc = new HDC((nint)wParam.Value);
                var control = new HWND(lParam.Value);
                PInvoke.SetBkColor(dc, new COLORREF(PInvoke.GetSysColor(SYS_COLOR_INDEX.COLOR_WINDOW)));
                if (control == _formError || _hotkeyErrors.ContainsValue(control))
                {
                    PInvoke.SetTextColor(dc, new COLORREF(ErrorRed));
                }
                else if (control == _version)
                {
                    PInvoke.SetTextColor(dc, new COLORREF(PInvoke.GetSysColor(SYS_COLOR_INDEX.COLOR_GRAYTEXT)));
                }

                return (nint)_background.Value;
            case PInvoke.WM_CLOSE:
                Close();
                return 0;
            default:
                return null;
        }
    }

    private void OnCommand(int id, int notification)
    {
        switch (id)
        {
            case IdOk:
                Ok();
                break;
            case IdCancel:
                Close();
                break;
            case IdBrowse when FolderPicker.Pick(_window.Handle, Text(_folder)) is { } folder:
                PInvoke.SetWindowText(_folder, folder);
                break;
            case IdFormat when notification == PInvoke.CBN_SELCHANGE:
                UpdateQualityEnabled();
                break;
            case IdQuality when notification == EnChange:
                CapQuality();
                break;
            case IdLoupe:
                UpdateLoupeEnabled();
                break;
            case >= IdHotkeyChecks and < IdHotkeyChecks + 4:
                var command = HotkeyRows[id - IdHotkeyChecks].Command;
                PInvoke.EnableWindow(_hotkeys[command].Handle, IsChecked(_hotkeyChecks[command]));
                break;
        }
    }

    private void CapQuality()
    {
        if (int.TryParse(Text(_quality), out var quality) && quality > AppSettings.MaxJpegQuality)
        {
            PInvoke.SetWindowText(_quality, AppSettings.MaxJpegQuality.ToString(System.Globalization.CultureInfo.InvariantCulture));
            PInvoke.SendMessage(_quality, EmSetSel, 3, 3); // caret after the text, where typing left it
        }
    }

    private void UpdateLoupeEnabled()
    {
        PInvoke.EnableWindow(_loupeZoom, IsChecked(_loupe));
        PInvoke.EnableWindow(_loupeSize, IsChecked(_loupe));
    }

    private void UpdateQualityEnabled() =>
        PInvoke.EnableWindow(_quality, Selected(_format) == (int)ImageFormat.Jpeg);

    private HFONT Font(int weight)
    {
        fixed (char* face = "Segoe UI")
        {
            return PInvoke.CreateFont(-(int)Math.Round(12 * _dpi / 96.0), 0, 0, 0, weight, 0, 0, 0, FONT_CHARSET.DEFAULT_CHARSET,
                FONT_OUTPUT_PRECISION.OUT_DEFAULT_PRECIS, FONT_CLIP_PRECISION.CLIP_DEFAULT_PRECIS, FONT_QUALITY.CLEARTYPE_QUALITY, 0, face);
        }
    }

    private int Scale(int value) => (int)Math.Round(value * _dpi / 96.0);

    private Rectangle Scale(Rectangle r) => new(Scale(r.X), Scale(r.Y), Scale(r.Width), Scale(r.Height));

    private Size Scale(Size s) => new(Scale(s.Width), Scale(s.Height));

    private HWND Child(string className, string text, WINDOW_STYLE style, Rectangle bounds, int id = 0, WINDOW_STYLE extra = 0, WINDOW_EX_STYLE exStyle = 0, HFONT? font = null)
    {
        var r = Scale(bounds);
        HWND handle;
        fixed (char* cls = className)
        fixed (char* caption = text)
        {
            handle = PInvoke.CreateWindowEx(exStyle, cls, caption, WINDOW_STYLE.WS_CHILD | WINDOW_STYLE.WS_VISIBLE | style | extra,
                r.X, r.Y, r.Width, r.Height, _window.Handle, new HMENU(id), _instance, null);
        }

        PInvoke.SendMessage(handle, PInvoke.WM_SETFONT, (nuint)(font ?? _font).Value, 1);
        return handle;
    }

    // SS_CENTERIMAGE (0x200) centres a one-line label vertically next to its 24 px field.
    private void Label(string text, int x, int y, int width) => Child("STATIC", text, 0, new Rectangle(x, y, width, 24), extra: (WINDOW_STYLE)0x200);

    private void Hint(string text, int x, int y, int width) => Child("STATIC", text, 0, new Rectangle(x, y - 4, width, 20));

    private void Section(string text, int y) => Child("STATIC", text, 0, new Rectangle(16, y, 300, 24), extra: (WINDOW_STYLE)0x200, font: _bold);

    // ES_AUTOHSCROLL (0x80) lets long paths scroll inside the box.
    private HWND Edit(string text, Rectangle bounds, WINDOW_STYLE extra = 0, int id = 0) =>
        Child("EDIT", text, WINDOW_STYLE.WS_TABSTOP | (WINDOW_STYLE)0x0080 | extra, bounds, id, exStyle: WINDOW_EX_STYLE.WS_EX_CLIENTEDGE);

    // CBS_DROPDOWNLIST = 3; the height is that of the open list.
    private HWND Combo(IEnumerable<string> items, int selected, Rectangle bounds, int id = 0)
    {
        var combo = Child("COMBOBOX", string.Empty, (WINDOW_STYLE)0x0003 | WINDOW_STYLE.WS_TABSTOP | WINDOW_STYLE.WS_VSCROLL, bounds, id);
        foreach (var item in items)
        {
            fixed (char* text = item)
            {
                PInvoke.SendMessage(combo, PInvoke.CB_ADDSTRING, 0, (nint)text);
            }
        }

        PInvoke.SendMessage(combo, PInvoke.CB_SETCURSEL, (nuint)selected, 0);
        return combo;
    }

    // BS_AUTOCHECKBOX = 3.
    private HWND Check(string text, bool value, int x, int y, int width, int id = 0)
    {
        var check = Child("BUTTON", text, WINDOW_STYLE.WS_TABSTOP | (WINDOW_STYLE)0x0003, new Rectangle(x, y, width, 24), id);
        PInvoke.SendMessage(check, PInvoke.BM_SETCHECK, value ? (nuint)DLG_BUTTON_CHECK_STATE.BST_CHECKED : 0, 0);
        return check;
    }

    // Centred on the monitor under the cursor; the outer size is the client size plus caption and borders.
    private void Place(Size client, WINDOW_STYLE style, WINDOW_EX_STYLE exStyle)
    {
        var frame = new RECT { right = client.Width, bottom = client.Height };
        PInvoke.AdjustWindowRectEx(&frame, style, false, exStyle);
        var size = new Size(frame.right - frame.left, frame.bottom - frame.top);
        var work = ScreenGrab.MonitorAt(ScreenGrab.CursorPosition(), workArea: true);
        PInvoke.SetWindowPos(_window.Handle, HWND.Null, work.X + ((work.Width - size.Width) / 2), work.Y + ((work.Height - size.Height) / 2),
            size.Width, size.Height, SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }
}