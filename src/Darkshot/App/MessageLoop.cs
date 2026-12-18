using Windows.Win32;
using Windows.Win32.Foundation;

namespace Darkshot.App;

internal static class MessageLoop
{
    // Blocks in GetMessage, so the idle process burns no CPU.
    // IsDialogMessage gives the open dialog (if any) Tab, Enter and Esc handling.
    public static void Run(Func<HWND> dialog)
    {
        while (PInvoke.GetMessage(out var msg, default, 0, 0) > 0)
        {
            var open = dialog();
            if (open != HWND.Null && PInvoke.IsDialogMessage(open, msg))
            {
                continue;
            }

            PInvoke.TranslateMessage(msg);
            PInvoke.DispatchMessage(msg);
        }
    }
}