using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Darkshot.Output;

// CF_DIB payload: BITMAPINFOHEADER + 32bpp pixels. Bottom-up rows on purpose: plenty of apps mishandle top-down DIBs
// from the clipboard and paste the image upside down.
internal static class DibFormat
{
    public const int HeaderSize = 40;

    public static int Size(RasterImage image) => HeaderSize + (image.Width * 4 * image.Height);

    public static byte[] Build(RasterImage image)
    {
        var bytes = new byte[Size(image)];
        Write(image, bytes);
        return bytes;
    }

    // Writes straight into the target (the clipboard's own memory) so a large capture is not copied twice.
    public static void Write(RasterImage image, Span<byte> target)
    {
        var rowBytes = image.Width * 4;
        var header = target[..HeaderSize];
        header.Clear();
        BinaryPrimitives.WriteInt32LittleEndian(header, HeaderSize);
        BinaryPrimitives.WriteInt32LittleEndian(header[4..], image.Width);
        BinaryPrimitives.WriteInt32LittleEndian(header[8..], image.Height);
        BinaryPrimitives.WriteInt16LittleEndian(header[12..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(header[14..], 32);
        BinaryPrimitives.WriteInt32LittleEndian(header[20..], rowBytes * image.Height);

        var source = MemoryMarshal.AsBytes(image.Pixels.AsSpan());
        for (var y = 0; y < image.Height; y++)
        {
            source.Slice(y * rowBytes, rowBytes).CopyTo(target[(HeaderSize + ((image.Height - 1 - y) * rowBytes))..]);
        }
    }
}