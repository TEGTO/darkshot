using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Memory;

namespace Darkshot.Output;

internal static unsafe class ClipboardWriter
{
    private const uint CfDib = 8;
    private const int OpenAttempts = 10;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(25);

    private delegate void SpanAction(Span<byte> target);

    // CF_DIB for every Windows app, plus "PNG" which browsers and chat apps prefer (lossless, smaller).
    public static void SetImage(HWND owner, RasterImage image, byte[] png)
    {
        Open(owner);
        try
        {
            PInvoke.EmptyClipboard();
            Put(CfDib, DibFormat.Size(image), target => DibFormat.Write(image, target));
            fixed (char* name = "PNG")
            {
                Put(PInvoke.RegisterClipboardFormat(name), png.Length, target => png.CopyTo(target));
            }
        }
        finally
        {
            PInvoke.CloseClipboard();
        }
    }

    // Another app (clipboard managers, RDP) may hold the clipboard for a moment.
    private static void Open(HWND owner)
    {
        var attempt = 1;
        while (!PInvoke.OpenClipboard(owner))
        {
            if (attempt++ == OpenAttempts)
            {
                throw new IOException("The clipboard is in use by another app.");
            }

            Thread.Sleep(RetryDelay);
        }
    }

    private static void Put(uint format, int length, SpanAction write)
    {
        var memory = PInvoke.GlobalAlloc(GLOBAL_ALLOC_FLAGS.GMEM_MOVEABLE, (nuint)length);
        if (memory.IsNull)
        {
            throw new IOException($"Not enough memory to put {length} bytes on the clipboard.");
        }

        var bits = PInvoke.GlobalLock(memory);
        if (bits is null)
        {
            PInvoke.GlobalFree(memory);
            throw new IOException($"GlobalLock failed for {length} bytes of clipboard memory.");
        }

        write(new Span<byte>(bits, length));
        PInvoke.GlobalUnlock(memory);

        // On success the clipboard owns the memory; only free it if the hand-over failed.
        if (PInvoke.SetClipboardData(format, new HANDLE(memory.Value)).IsNull)
        {
            PInvoke.GlobalFree(memory);
            throw new IOException($"SetClipboardData failed for format {format}.");
        }
    }
}