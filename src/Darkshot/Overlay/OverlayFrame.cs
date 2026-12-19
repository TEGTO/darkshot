using System.Drawing;
using Darkshot.Annotations;

namespace Darkshot.Overlay;

// Everything drawn on top of the frozen screen for one state. Diffing two frames gives the dirty rectangles.
// Annotations are not part of it: the editor reports their dirty areas itself.
internal sealed record OverlayFrame(
    Rectangle? Selection,
    Rectangle? SelectionChrome,
    string? LabelText,
    Rectangle? Label,
    Rectangle? Loupe,
    Toolbars? Toolbars = null,
    ToolbarButton? Hovered = null,
    Tool? ActiveTool = null,
    uint Color = 0,
    string? TooltipText = null,
    Rectangle? Tooltip = null)
{
    public static OverlayFrame Empty { get; } = new(null, null, null, null, null);

    public static OverlayFrame Build(OverlaySession session, OverlayMetrics metrics, Func<string, Size> measureLabel, Func<Point, Rectangle> monitorAt)
    {
        var state = session.State;
        var loupe = state.ShowLoupe && metrics.LoupeEnabled ? LoupeFor(state, metrics, monitorAt) : null;
        if (state.Selection is not { Width: > 0, Height: > 0 } selection)
        {
            return new OverlayFrame(null, null, null, null, loupe);
        }

        var text = session.WidthReadout ? $"Width {session.Editor.Style.Width}" : LoupeText.Size(selection);
        var toolbars = session.Toolbars;
        var hovered = session.Hovered;
        string? tooltipText = null;
        Rectangle? tooltip = null;
        if (toolbars is not null && hovered is { } button)
        {
            tooltipText = Toolbars.Tooltip(button);
            tooltip = toolbars.TooltipFor(button, measureLabel(tooltipText), selection, monitorAt(state.Cursor), metrics.Gap);
        }

        return new OverlayFrame(
            selection,
            OverlayLayout.SelectionChrome(selection, metrics),
            text,
            OverlayLayout.SizeLabel(selection, measureLabel(text), state.Bounds, metrics.Gap),
            loupe,
            toolbars,
            hovered,
            session.Editor.Tool,
            session.Editor.Style.Color,
            tooltipText,
            tooltip);
    }

    public IEnumerable<Rectangle> Areas()
    {
        Rectangle?[] areas = [SelectionChrome, Label, Loupe, Toolbars?.Vertical, Toolbars?.Horizontal, Tooltip];
        foreach (var area in areas)
        {
            if (area is { } value)
            {
                yield return value;
            }
        }
    }

    // Old areas must be repainted to erase stale chrome, new areas to draw it.
    public static IEnumerable<Rectangle> DirtyRects(OverlayFrame previous, OverlayFrame next) =>
        previous == next ? [] : previous.Areas().Concat(next.Areas());

    private static Rectangle? LoupeFor(OverlayState state, OverlayMetrics metrics, Func<Point, Rectangle> monitorAt) =>
        OverlayLayout.Loupe(state.Cursor, monitorAt(state.Cursor), metrics.LoupeSize, metrics.Gap * 3);
}