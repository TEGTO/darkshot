using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Darkshot.Overlay;

internal delegate OverlayCommand? CommandChooser(HWND owner, Func<OverlayCommand, bool> enabled);

// The overlay's right-click menu, as in Lightshot.
internal static unsafe class OverlayMenu
{
    private static readonly (OverlayCommand? Command, string Text)[] Items =
    [
        (OverlayCommand.Copy, "Copy\tCtrl+C"),
        (OverlayCommand.Save, "Save\tCtrl+S"),
        (OverlayCommand.Pin, "Pin to screen"),
        (null, string.Empty),
        (OverlayCommand.SelectFullscreen, "Select fullscreen\tCtrl+A"),
        (OverlayCommand.ClearSelection, "Clear selection\tDel"),
        (null, string.Empty),
        (OverlayCommand.Cancel, "Cancel\tEsc"),
    ];

    public static OverlayCommand? Choose(HWND owner, Func<OverlayCommand, bool> enabled)
    {
        var menu = PInvoke.CreatePopupMenu();
        foreach (var (command, text) in Items)
        {
            var flags = command switch
            {
                null => MENU_ITEM_FLAGS.MF_SEPARATOR,
                { } c when enabled(c) => MENU_ITEM_FLAGS.MF_STRING,
                _ => MENU_ITEM_FLAGS.MF_STRING | MENU_ITEM_FLAGS.MF_GRAYED,
            };
            fixed (char* label = text)
            {
                PInvoke.AppendMenu(menu, flags, (nuint)(command ?? 0), label);
            }
        }

        System.Drawing.Point cursor;
        PInvoke.GetCursorPos(&cursor);
        var chosen = PInvoke.TrackPopupMenu(menu, TRACK_POPUP_MENU_FLAGS.TPM_RIGHTBUTTON | TRACK_POPUP_MENU_FLAGS.TPM_RETURNCMD | TRACK_POPUP_MENU_FLAGS.TPM_NONOTIFY,
            cursor.X, cursor.Y, 0, owner, null);
        PInvoke.DestroyMenu(menu);
        return chosen.Value == 0 ? null : (OverlayCommand)chosen.Value;
    }
}