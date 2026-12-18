using System.Drawing;

namespace Darkshot.Overlay;

// Everything drawn on top of the frozen screen for one state. Diffing two frames gives the dirty rectangles.
internal sealed record OverlayFrame(
    Rectangle? Selection,
    Rectangle? SelectionChrome,
    string? LabelText,
    Rectangle? Label,
    Rectangle? Loupe)
{
    public static OverlayFrame Empty { get; } = new(null, null, null, null, null);

    public static OverlayFrame Build(OverlayState state, OverlayMetrics metrics, Func<string, Size> measureLabel, Func<Point, Rectangle> monitorAt)
    {
        if (state.Selection is not { Width: > 0, Height: > 0 } selection)
        {
            return new OverlayFrame(null, null, null, null, LoupeFor(state, metrics, monitorAt));
        }

        var text = LoupeText.Size(selection);
        return new OverlayFrame(
            selection,
            OverlayLayout.SelectionChrome(selection, metrics),
            text,
            OverlayLayout.SizeLabel(selection, measureLabel(text), state.Bounds, metrics.Gap),
            LoupeFor(state, metrics, monitorAt));
    }

    public IEnumerable<Rectangle> Areas()
    {
        if (SelectionChrome is { } chrome)
        {
            yield return chrome;
        }

        if (Label is { } label)
        {
            yield return label;
        }

        if (Loupe is { } loupe)
        {
            yield return loupe;
        }
    }

    // Old areas must be repainted to erase stale chrome, new areas to draw it.
    public static IEnumerable<Rectangle> DirtyRects(OverlayFrame previous, OverlayFrame next) =>
        previous == next ? [] : previous.Areas().Concat(next.Areas());

    private static Rectangle? LoupeFor(OverlayState state, OverlayMetrics metrics, Func<Point, Rectangle> monitorAt) =>
        state.ShowLoupe ? OverlayLayout.Loupe(state.Cursor, monitorAt(state.Cursor), metrics.LoupeSize, metrics.Gap * 3) : null;
}