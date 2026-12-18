using System.Numerics;
using System.Runtime.InteropServices;

namespace Darkshot.Capture;

internal static class Dimmer
{
    // Halving every BGRA channel: a shift plus mask per pixel, vectorised. ~50% dim, like the classic overlay look.
    private const uint HalfMask = 0x7F7F7F7F;

    public static void Halve(ReadOnlySpan<uint> source, Span<uint> target)
    {
        if (target.Length < source.Length)
        {
            throw new ArgumentException("Target is smaller than source.", nameof(target));
        }

        var i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            var mask = new Vector<uint>(HalfMask);
            var sourceVectors = MemoryMarshal.Cast<uint, Vector<uint>>(source);
            var targetVectors = MemoryMarshal.Cast<uint, Vector<uint>>(target);
            for (var v = 0; v < sourceVectors.Length; v++)
            {
                targetVectors[v] = (sourceVectors[v] >> 1) & mask;
            }

            i = sourceVectors.Length * Vector<uint>.Count;
        }

        for (; i < source.Length; i++)
        {
            target[i] = (source[i] >> 1) & HalfMask;
        }
    }
}