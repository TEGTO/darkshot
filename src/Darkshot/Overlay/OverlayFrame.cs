using Darkshot.Annotations;
using System.Drawing;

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
    Rectangle? Tooltip = null,
    Rectangle? Brush = null,
    (Tool Freehand, Tool Lines, Tool Shapes) Shown = default,
    ToolbarButton? Flyout = null,
    Rectangle? FlyoutArea = null,
    Tool? FlyoutHovered = null)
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
        var flyoutArea = session.FlyoutArea;
        var flyoutHovered = session.FlyoutHovered;
        if (flyoutArea is { } row && flyoutHovered is { } item)
        {
            tooltipText = Toolbars.TooltipOf(item);
            var index = Array.IndexOf(Toolbars.ToolsOf(session.Flyout!.Value), item);
            var cell = new Rectangle(row.X + (index * metrics.ButtonSize), row.Y, metrics.ButtonSize, metrics.ButtonSize);
            tooltip = OverlayLayout.Below(cell, measureLabel(tooltipText), monitorAt(state.Cursor), metrics.Gap);
        }
        else if (toolbars is not null && hovered is { } button && flyoutArea is null) // an open flyout would sit under it
        {
            tooltipText = Toolbars.ToolsOf(button).Length > 0 ? Toolbars.Tooltip(button, session.Shown(button)) : Toolbars.Tooltip(button);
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
            tooltip,
            BrushFor(session),
            (session.Shown(ToolbarButton.Freehand), session.Shown(ToolbarButton.Lines), session.Shown(ToolbarButton.Shapes)),
            session.Flyout,
            flyoutArea,
            flyoutHovered);
    }

    public IEnumerable<Rectangle> Areas() => new[] { SelectionChrome }.OfType<Rectangle>().Concat(Floating());

    // Old areas must be repainted to erase stale chrome, new areas to draw it. When only the brush circle moved (every
    // mouse move with a tool) just its two spots are repainted.
    public static IEnumerable<Rectangle> DirtyRects(OverlayFrame previous, OverlayFrame next)
    {
        if (previous == next)
        {
            return [];
        }

        return previous with { Brush = null } == next with { Brush = null }
            ? new[] { previous.Brush, next.Brush }.OfType<Rectangle>()
            : previous.Floating().Concat(next.Floating()).Concat(SelectionChanges(previous, next));
    }

    private IEnumerable<Rectangle> Floating() =>
        new[] { Label, Loupe, Toolbars?.Vertical, Toolbars?.Horizontal, Tooltip, Brush, FlyoutArea }.OfType<Rectangle>();

    // A moved or resized selection only changes between its old and new outlines (the image and the annotations
    // underneath stay put), so a drag repaints thin strips instead of the whole selection every mouse move.
    private static IEnumerable<Rectangle> SelectionChanges(OverlayFrame previous, OverlayFrame next)
    {
        if (previous is not { Selection: { } before, SelectionChrome: { } oldChrome }
            || next is not { Selection: { } after, SelectionChrome: { } newChrome })
        {
            return new[] { previous.SelectionChrome, next.SelectionChrome }.OfType<Rectangle>();
        }

        return SelectionGeometry.Subtract(before, after)
            .Concat(SelectionGeometry.Subtract(after, before))
            .Concat(Outline(oldChrome, before))
            .Concat(Outline(newChrome, after));
    }

    // The border and handles: the chrome minus the selection's middle, which they reach into as far as they overhang.
    private static IEnumerable<Rectangle> Outline(Rectangle chrome, Rectangle selection)
    {
        var overhang = selection.Left - chrome.Left;
        return SelectionGeometry.Subtract(chrome, Rectangle.Inflate(selection, -overhang, -overhang));
    }

    // Lightshot-style: a circle the size of the stroke follows the cursor wherever a click would draw.
    private static Rectangle? BrushFor(OverlaySession session) =>
        session.Editor.Tool is { } tool and not (Tool.Text or Tool.FilledRectangle) && (session.Editor.IsDrawing || session.IsDrawingArea(session.State.Cursor))
            ? OverlayLayout.Brush(session.State.Cursor, ShapeGeometry.StrokeWidth(tool, session.Editor.Style.Width))
            : null;

    private static Rectangle? LoupeFor(OverlayState state, OverlayMetrics metrics, Func<Point, Rectangle> monitorAt) =>
        OverlayLayout.Loupe(state.Cursor, monitorAt(state.Cursor), metrics.LoupeSize, metrics.Gap * 3);
}