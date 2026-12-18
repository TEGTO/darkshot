using System.Drawing;
using System.Globalization;

namespace Darkshot.Overlay;

internal static class LoupeText
{
    // Pixels are BGRA as stored in the DIB; shown as the familiar #RRGGBB.
    public static string Describe(Point screen, uint bgra) =>
        string.Create(CultureInfo.InvariantCulture, $"{screen.X}, {screen.Y}\n#{(bgra >> 16) & 0xFF:X2}{(bgra >> 8) & 0xFF:X2}{bgra & 0xFF:X2}");

    public static string Size(Rectangle selection) =>
        string.Create(CultureInfo.InvariantCulture, $"{selection.Width} × {selection.Height}");
}