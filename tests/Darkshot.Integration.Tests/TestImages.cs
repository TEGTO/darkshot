using Darkshot.Capture;
using System.Runtime.InteropServices;

namespace Darkshot.Integration.Tests;

// Set DARKSHOT_TEST_IMAGES=<folder> to dump rendered frames as BMP files for eyeballing.
internal static class TestImages
{
    public static void SaveIfRequested(CapturedScreen image, string name)
    {
        var folder = Environment.GetEnvironmentVariable("DARKSHOT_TEST_IMAGES");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        Directory.CreateDirectory(folder);
        var width = image.ScreenBounds.Width;
        var height = image.ScreenBounds.Height;
        var pixels = MemoryMarshal.AsBytes(image.OriginalPixels());

        using var file = File.Create(Path.Combine(folder, $"{name}.bmp"));
        using var writer = new BinaryWriter(file);
        writer.Write((ushort)0x4D42); // "BM"
        writer.Write(14 + 40 + pixels.Length);
        writer.Write(0);
        writer.Write(14 + 40);
        writer.Write(40);
        writer.Write(width);
        writer.Write(-height); // top-down, same as the DIB
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(0);
        writer.Write(pixels.Length);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        writer.Write(pixels);
    }
}