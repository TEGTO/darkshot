using System.Drawing;

namespace Darkshot.Output;

// Top-down BGRA pixels of the final image, independent of any GDI handle so it outlives the overlay.
internal sealed record RasterImage(int Width, int Height, uint[] Pixels)
{
    // Screen DIBs come back from BitBlt with alpha 0; clipboard readers and encoders that honour alpha would see a
    // fully transparent image, so force it opaque.
    private const uint Opaque = 0xFF000000;

    public static RasterImage Crop(ReadOnlySpan<uint> source, int sourceWidth, Rectangle area)
    {
        var pixels = new uint[area.Width * area.Height];
        for (var y = 0; y < area.Height; y++)
        {
            var row = source.Slice(((area.Y + y) * sourceWidth) + area.X, area.Width);
            var target = pixels.AsSpan(y * area.Width, area.Width);
            for (var x = 0; x < row.Length; x++)
            {
                target[x] = row[x] | Opaque;
            }
        }

        return new RasterImage(area.Width, area.Height, pixels);
    }
}