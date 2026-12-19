using Darkshot.Output;
using Darkshot.Settings;
using System.Buffers.Binary;

namespace Darkshot.Integration.Tests.Output;

public sealed class WicEncoderTests
{
    // 2×2 BGRA: red, green / blue, white.
    private static readonly RasterImage Image = new(2, 2, [0xFFFF0000, 0xFF00FF00, 0xFF0000FF, 0xFFFFFFFF]);

    [Test]
    public void Encode_Png_WritesSignatureAndSize()
    {
        var bytes = WicEncoder.Encode(Image, ImageFormat.Png, 90);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(bytes.AsSpan(0, 8).ToArray(), Is.EqualTo(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }));
            Assert.That(BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)), Is.EqualTo(2), "IHDR width");
            Assert.That(BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20)), Is.EqualTo(2), "IHDR height");
        }
    }

    [Test]
    public void Encode_Jpeg_StartsWithSoiMarker()
    {
        var bytes = WicEncoder.Encode(Image, ImageFormat.Jpeg, 90);

        Assert.That(bytes.AsSpan(0, 3).ToArray(), Is.EqualTo(new byte[] { 0xFF, 0xD8, 0xFF }));
    }

    [Test]
    public void Encode_JpegQuality_ChangesSize()
    {
        var noisy = new RasterImage(64, 64, [.. Enumerable.Range(0, 64 * 64).Select(i => (uint)(i * 2654435761u) | 0xFF000000)]);

        var low = WicEncoder.Encode(noisy, ImageFormat.Jpeg, 10);
        var high = WicEncoder.Encode(noisy, ImageFormat.Jpeg, 100);

        Assert.That(high, Has.Length.GreaterThan(low.Length * 2));
    }

    [TestCase(0)]
    [TestCase(100)]
    public void Encode_JpegQualityAtTheEnds_IsAccepted(int quality)
    {
        var bytes = WicEncoder.Encode(Image, ImageFormat.Jpeg, quality);

        Assert.That(bytes.AsSpan(0, 3).ToArray(), Is.EqualTo(new byte[] { 0xFF, 0xD8, 0xFF }));
    }

    [Test]
    public void Encode_Bmp_KeepsExactPixels()
    {
        var bytes = WicEncoder.Encode(Image, ImageFormat.Bmp, 90);
        var dataOffset = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(10));
        var height = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(22));
        // 24bpp rows padded to 4 bytes: 2 px × 3 = 6 → 8.
        byte[] Pixel(int x, int y)
        {
            var row = height > 0 ? 1 - y : y;
            return bytes.AsSpan(dataOffset + (row * 8) + (x * 3), 3).ToArray();
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(bytes.AsSpan(0, 2).ToArray(), Is.EqualTo("BM"u8.ToArray()));
            Assert.That(BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(28)), Is.EqualTo(24), "bit count");
            Assert.That(Pixel(0, 0), Is.EqualTo(new byte[] { 0x00, 0x00, 0xFF }), "red");
            Assert.That(Pixel(1, 0), Is.EqualTo(new byte[] { 0x00, 0xFF, 0x00 }), "green");
            Assert.That(Pixel(0, 1), Is.EqualTo(new byte[] { 0xFF, 0x00, 0x00 }), "blue");
            Assert.That(Pixel(1, 1), Is.EqualTo(new byte[] { 0xFF, 0xFF, 0xFF }), "white");
        }
    }
}