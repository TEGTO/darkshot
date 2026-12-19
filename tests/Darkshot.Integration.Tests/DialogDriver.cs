using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Darkshot.Integration.Tests;

// Opens a real modal dialog on its own STA thread, waits for it, then presses OK or Cancel through window messages.
internal static partial class DialogDriver
{
    public const nuint IdOk = 1;
    public const nuint IdCancel = 2;
    private const uint WmCommand = 0x0111;
    private static readonly TimeSpan DialogTimeout = TimeSpan.FromSeconds(10);

    public static T ShowAndPress<T>(Func<T> show, nuint button)
    {
        T result = default!;
        uint threadId = 0;
        var dialogThread = new Thread(() =>
        {
            Volatile.Write(ref threadId, GetCurrentThreadId());
            result = show();
        });
        dialogThread.SetApartmentState(ApartmentState.STA);
        dialogThread.Start();

        var dialog = WaitForDialog(() => Volatile.Read(ref threadId));
        Assert.That(dialog, Is.Not.EqualTo(nint.Zero), "dialog never appeared");
        PostMessageW(dialog, WmCommand, button, 0);
        Assert.That(dialogThread.Join(DialogTimeout), Is.True, "dialog did not close");
        return result;
    }

    private static nint WaitForDialog(Func<uint> threadId)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < DialogTimeout)
        {
            var found = nint.Zero;
            if (threadId() is var id and not 0)
            {
                EnumWindowsProc callback = (hwnd, _) =>
                {
                    found = IsWindowVisible(hwnd) ? hwnd : nint.Zero;
                    return found == nint.Zero;
                };
                EnumThreadWindows(id, Marshal.GetFunctionPointerForDelegate(callback), 0);
                GC.KeepAlive(callback);
            }

            if (found != nint.Zero)
            {
                return found;
            }

            Thread.Sleep(50);
        }

        return nint.Zero;
    }

    private delegate bool EnumWindowsProc(nint hwnd, nint lParam);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumThreadWindows(uint threadId, nint callback, nint lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessageW(nint hwnd, uint msg, nuint wParam, nint lParam);
}