using Darkshot.Native;
using Darkshot.Output;
using Darkshot.Settings;
using System.Runtime.InteropServices;

namespace Darkshot.Integration.Tests.Output;

// Uses the real clipboard: whatever was on it before the run is replaced.
[NonParallelizable]
public sealed partial class ImageOutputTests
{
    private const uint CfDib = 8;
    private static readonly RasterImage Image = new(3, 2, [1, 2, 3, 4, 5, 6]);

    private NativeWindow _window = null!;
    private string _folder = null!;

    [SetUp]
    public void SetUp()
    {
        _window = new NativeWindow("Darkshot.Tests.ClipboardOwner", WindowOptions.Hidden, (_, _, _) => null);
        _folder = Path.Combine(Path.GetTempPath(), "darkshot-tests", Guid.NewGuid().ToString("N"));
    }

    [TearDown]
    public void TearDown()
    {
        _window.Dispose();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Test]
    public void Copy_Image_PutsDibAndPngOnClipboard()
    {
        var output = new ImageOutput(_window.Handle, () => new AppSettings());

        var saved = output.Copy(Image);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(saved, Is.Null, "auto-save is off by default");
            Assert.That(ReadClipboard(CfDib), Is.EqualTo(DibFormat.Build(Image)));
            Assert.That(ReadClipboard(RegisterClipboardFormatW("PNG")).AsSpan(1, 3).ToArray(), Is.EqualTo("PNG"u8.ToArray()));
        }
    }

    [Test]
    public void Copy_AutoSaveOn_AlsoWritesFileInChosenFormat()
    {
        var settings = new AppSettings { AutoSaveOnCopy = true, SaveFolder = _folder, Format = ImageFormat.Jpeg, FileNamePattern = "shot" };
        var output = new ImageOutput(_window.Handle, () => settings);

        var first = output.Copy(Image);
        var second = output.Copy(Image);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EqualTo(Path.Combine(_folder, "shot.jpg")));
            Assert.That(second, Is.EqualTo(Path.Combine(_folder, "shot_1.jpg")), "never overwrites");
            Assert.That(File.ReadAllBytes(first!).AsSpan(0, 2).ToArray(), Is.EqualTo(new byte[] { 0xFF, 0xD8 }));
        }
    }

    private byte[] ReadClipboard(uint format)
    {
        // Clipboard history (and other viewers) open the clipboard right after each change; retry like the app does.
        var opened = OpenClipboard((nint)_window.Handle);
        for (var attempt = 1; !opened && attempt < 20; attempt++)
        {
            Thread.Sleep(25);
            opened = OpenClipboard((nint)_window.Handle);
        }

        Assert.That(opened, Is.True, "OpenClipboard");
        try
        {
            var memory = GetClipboardData(format);
            Assert.That(memory, Is.Not.EqualTo(nint.Zero), $"format {format} missing");
            var data = GlobalLock(memory);
            try
            {
                var bytes = new byte[(int)GlobalSize(memory)];
                Marshal.Copy(data, bytes, 0, bytes.Length);
                return bytes;
            }
            finally
            {
                GlobalUnlock(memory);
            }
        }
        finally
        {
            CloseClipboard();
        }
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(nint owner);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();

    [LibraryImport("user32.dll")]
    private static partial nint GetClipboardData(uint format);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterClipboardFormatW(string name);

    [LibraryImport("kernel32.dll")]
    private static partial nint GlobalLock(nint memory);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(nint memory);

    [LibraryImport("kernel32.dll")]
    private static partial nuint GlobalSize(nint memory);
}