using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Darkshot.App;

internal sealed record TrayMenuItem(AppCommand Command, string Text, bool Enabled = true)
{
    public static TrayMenuItem Separator { get; } = new(0, string.Empty);
}

internal sealed unsafe class TrayIcon : IDisposable
{
    private const uint IconId = 1;

    private readonly HWND _owner;
    private readonly uint _callbackMessage;
    private readonly HICON _icon;
    private readonly HICON _balloonIcon;
    private bool _disposed;

    public TrayIcon(HWND owner, string iconPath, uint callbackMessage)
    {
        _owner = owner;
        _callbackMessage = callbackMessage;
        _icon = Load(iconPath, PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXSMICON));
        _balloonIcon = Load(iconPath, PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXICON));

        Add();
    }

    // Also called after Explorer restarts (TaskbarCreated), which drops every tray icon.
    public void Add()
    {
        var data = CreateData();
        data.uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE | NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP;
        data.uCallbackMessage = _callbackMessage;
        data.hIcon = _icon;
        data.szTip = "Darkshot";
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_ADD, &data);
    }

    public void ShowBalloon(string title, string text)
    {
        var data = CreateData();
        data.uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_INFO;
        data.szInfoTitle = Truncate(title, data.szInfoTitle.Length);
        data.szInfo = Truncate(text, data.szInfo.Length);
        // Our own icon: the stock info/warning glyphs render as a plain white symbol in Windows 11 notifications.
        data.dwInfoFlags = NOTIFY_ICON_INFOTIP_FLAGS.NIIF_USER | NOTIFY_ICON_INFOTIP_FLAGS.NIIF_LARGE_ICON;
        data.hBalloonIcon = _balloonIcon;
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_MODIFY, &data);
    }

    public AppCommand? ShowMenu(IEnumerable<TrayMenuItem> items)
    {
        var menu = PInvoke.CreatePopupMenu();
        foreach (var item in items)
        {
            var flags = item.Enabled ? MENU_ITEM_FLAGS.MF_STRING : MENU_ITEM_FLAGS.MF_STRING | MENU_ITEM_FLAGS.MF_GRAYED;
            if (item == TrayMenuItem.Separator)
            {
                flags = MENU_ITEM_FLAGS.MF_SEPARATOR;
            }

            fixed (char* text = item.Text)
            {
                PInvoke.AppendMenu(menu, flags, (nuint)item.Command, text);
            }
        }

        System.Drawing.Point cursor;
        PInvoke.GetCursorPos(&cursor);
        // Without foreground + the trailing WM_NULL the menu won't close when the user clicks elsewhere (KB135788).
        PInvoke.SetForegroundWindow(_owner);
        var chosen = PInvoke.TrackPopupMenu(menu, TRACK_POPUP_MENU_FLAGS.TPM_RIGHTBUTTON | TRACK_POPUP_MENU_FLAGS.TPM_RETURNCMD | TRACK_POPUP_MENU_FLAGS.TPM_NONOTIFY,
            cursor.X, cursor.Y, 0, _owner, null);
        PInvoke.PostMessage(_owner, PInvoke.WM_NULL, default, default);
        PInvoke.DestroyMenu(menu);
        return chosen.Value == 0 ? null : (AppCommand)chosen.Value;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        var data = CreateData();
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, &data);
        PInvoke.DestroyIcon(_icon);
        PInvoke.DestroyIcon(_balloonIcon);
    }

    private static HICON Load(string iconPath, int size)
    {
        fixed (char* path = iconPath)
        {
            return new HICON(PInvoke.LoadImage(HINSTANCE.Null, path, GDI_IMAGE_TYPE.IMAGE_ICON, size, size, IMAGE_FLAGS.LR_LOADFROMFILE).Value);
        }
    }

    private static string Truncate(string text, int bufferLength) =>
        text.Length < bufferLength ? text : text[..(bufferLength - 1)];

    private NOTIFYICONDATAW CreateData() => new()
    {
        cbSize = (uint)sizeof(NOTIFYICONDATAW),
        hWnd = _owner,
        uID = IconId,
    };
}