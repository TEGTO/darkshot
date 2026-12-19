using System.Drawing;

namespace Darkshot.Annotations;

internal enum Tool
{
    Pen,
    Line,
    Arrow,
    Rectangle,
    Marker,
    Text,
    Eraser, // rubs out what was drawn before it, back to the screenshot underneath
    FilledRectangle,
    Ellipse,
    Triangle, // apex at the top middle of the dragged box, base along its bottom
}

// Coverage (0–255) of rendered text, one byte per pixel, rows top-down. Height is the line height even when empty.
// Advances[i] is the x just past character i, for the caret and for clicks; null spreads the width evenly.
internal sealed record TextMask(int Width, int Height, byte[] Coverage, int[]? Advances = null);

// One vector annotation in screen-client coordinates; flattened into pixels only when painted or exported.
// Color is 0xRRGGBB, the same layout as a BGRA pixel without alpha.
// Content keeps the typed string so text can be reopened for editing.
internal sealed record Shape(Tool Tool, uint Color, int Width, IReadOnlyList<PointF> Points, TextMask? Text = null, string? Content = null);

// Last-used color and width, kept across captures for the app's lifetime.
internal sealed class AnnotationStyle
{
    public const int MinWidth = 1;
    public const int MaxWidth = 20;

    public uint Color { get; set; } = 0xFF3B30;

    public int Width { get; set; } = 3;
}