using System.Buffers.Binary;
using System.Drawing;
using Darkshot.Output;
using Darkshot.Settings;

namespace Darkshot.Tests.Output;

public sealed class RasterImageTests
{
    [Test]
    public void Crop_Area_CopiesThoseRowsAndForcesOpaque()
    {
        // 4×3 source where each pixel encodes its own (x, y); alpha 0 like a BitBlt'd screen.
        var source = Enumerable.Range(0, 12).Select(i => (uint)(((i % 4) << 8) | (i / 4))).ToArray();

        var image = RasterImage.Crop(source, 4, new Rectangle(1, 1, 2, 2));

        Assert.That(image.Pixels, Is.EqualTo(new uint[] { 0xFF000101, 0xFF000201, 0xFF000102, 0xFF000202 }));
    }
}

public sealed class DibFormatTests
{
    [Test]
    public void Build_Image_WritesInfoHeader()
    {
        var bytes = DibFormat.Build(new RasterImage(3, 2, new uint[6]));
        var header = bytes.AsSpan();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(BinaryPrimitives.ReadInt32LittleEndian(header), Is.EqualTo(40), "biSize");
            Assert.That(BinaryPrimitives.ReadInt32LittleEndian(header[4..]), Is.EqualTo(3), "biWidth");
            Assert.That(BinaryPrimitives.ReadInt32LittleEndian(header[8..]), Is.EqualTo(2), "biHeight positive = bottom-up");
            Assert.That(BinaryPrimitives.ReadInt16LittleEndian(header[14..]), Is.EqualTo(32), "biBitCount");
            Assert.That(bytes, Has.Length.EqualTo(40 + (3 * 2 * 4)));
        }
    }

    [Test]
    public void Build_TwoRows_StoresBottomRowFirst()
    {
        var bytes = DibFormat.Build(new RasterImage(1, 2, [0x11111111, 0x22222222]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(40)), Is.EqualTo(0x22222222u));
            Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(44)), Is.EqualTo(0x11111111u));
        }
    }
}

public sealed class ImageFormatsTests
{
    [TestCase("a.png", "Png")]
    [TestCase(@"C:\x\B.JPG", "Jpeg")]
    [TestCase("c.jpeg", "Jpeg")]
    [TestCase("d.bmp", "Bmp")]
    public void FromPath_KnownExtension_MapsToFormat(string path, string expected)
    {
        Assert.That(ImageFormats.FromPath(path).ToString(), Is.EqualTo(expected));
    }

    [TestCase("e.gif")]
    [TestCase("noextension")]
    public void FromPath_UnknownExtension_ReturnsNull(string path)
    {
        Assert.That(ImageFormats.FromPath(path), Is.Null);
    }

    [Test]
    public void Extension_EveryFormat_RoundTripsThroughFromPath()
    {
        foreach (var format in Enum.GetValues<ImageFormat>())
        {
            Assert.That(ImageFormats.FromPath("x" + ImageFormats.Extension(format)), Is.EqualTo(format));
        }
    }
}