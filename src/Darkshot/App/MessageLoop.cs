using Windows.Win32;

namespace Darkshot.App;

internal static class MessageLoop
{
    // Blocks in GetMessage, so the idle process burns no CPU.
    public static void Run()
    {
        while (PInvoke.GetMessage(out var msg, default, 0, 0) > 0)
        {
            PInvoke.TranslateMessage(msg);
            PInvoke.DispatchMessage(msg);
        }
    }
}