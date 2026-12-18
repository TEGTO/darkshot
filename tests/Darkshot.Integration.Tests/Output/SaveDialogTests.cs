using System.Diagnostics;
using System.Runtime.InteropServices;
using Darkshot.Output;
using Darkshot.Settings;
using Windows.Win32.Foundation;

namespace Darkshot.Integration.Tests.Output;

// Drives the real Explorer Save dialog: it flashes on screen for a moment.
[NonParallelizable]
public sealed class SaveDialogTests
{
    private const uint WmCommand = 0x0111;
    private const nuint IdOk = 1;
    private const nuint IdCancel = 2;
    private static readonly TimeSpan DialogTimeout = TimeSpan.FromSeconds(10);

    private string _folder = null!;

    [SetUp]
    public void SetUp() => _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "darkshot-tests", Guid.NewGuid().ToString("N"))).FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, recursive: true);

    [Test]
    public void Show_OkWithSuggestedName_ReturnsPathAndFormat()
    {
        var result = ShowAndPress(IdOk, "shot.jpg", ImageFormat.Jpeg);

        Assert.That(result, Is.EqualTo((Path.Combine(_folder, "shot.jpg"), ImageFormat.Jpeg)));
    }

    [Test]
    public void Show_Cancel_ReturnsNull()
    {
        Assert.That(ShowAndPress(IdCancel, "shot.png", ImageFormat.Png), Is.Null);
    }

    private (string Path, ImageFormat Format)? ShowAndPress(nuint button, string fileName, ImageFormat format)
    {
        (string, ImageFormat)? result = null;
        uint threadId = 0;
        var dialogThread = new Thread(() =>
        {
            Volatile.Write(ref threadId, GetCurrentThreadId());
            result = SaveDialog.Show(HWND.Null, _folder, fileName, format);
        });
        dialogThread.SetApartmentState(ApartmentState.STA);
        dialogThread.Start();

        var dialog = WaitForDialog(() => Volatile.Read(ref threadId));
        Assert.That(dialog, Is.Not.EqualTo(nint.Zero), "Save dialog never appeared");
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
                EnumThreadWindows(id, (hwnd, _) =>
                {
                    found = IsWindowVisible(hwnd) ? hwnd : nint.Zero;
                    return found == nint.Zero;
                }, 0);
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

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumThreadWindows(uint threadId, EnumWindowsProc callback, nint lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessageW(nint hwnd, uint msg, nuint wParam, nint lParam);
}