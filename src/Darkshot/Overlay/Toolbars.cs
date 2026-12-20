using Darkshot.Annotations;
using System.Drawing;

namespace Darkshot.Overlay;

// Tool buttons first: Freehand, Lines and Shapes are groups (one button, a flyout with the rest), Photoshop-style.
internal enum ToolbarButton
{
    Freehand,
    Lines,
    Shapes,
    Text,
    Eraser,
    Color,
    Undo,
    Pin,
    Copy,
    Save,
    Close,
}

// The two icon-only bars: tools down the right of the selection, actions along its bottom.
internal sealed record Toolbars(Rectangle Vertical, Rectangle Horizontal, int ButtonSize)
{
    public static readonly ToolbarButton[] VerticalButtons =
        [ToolbarButton.Freehand, ToolbarButton.Lines, ToolbarButton.Shapes, ToolbarButton.Text, ToolbarButton.Eraser, ToolbarButton.Color];

    // The tools behind a button, in flyout order; the first is the one picked until another is chosen.
    public static Tool[] ToolsOf(ToolbarButton button) => button switch
    {
        ToolbarButton.Freehand => [Tool.Pen, Tool.Marker],
        ToolbarButton.Lines => [Tool.Arrow, Tool.Line],
        ToolbarButton.Shapes => [Tool.Rectangle, Tool.FilledRectangle, Tool.Ellipse, Tool.Triangle],
        ToolbarButton.Text => [Tool.Text],
        ToolbarButton.Eraser => [Tool.Eraser],
        _ => [],
    };

    public static bool IsGroup(ToolbarButton button) => ToolsOf(button).Length > 1;

    public static ToolbarButton ButtonOf(Tool tool) => VerticalButtons.First(b => ToolsOf(b).Contains(tool));

    public static string TooltipOf(Tool tool) => tool switch
    {
        Tool.Pen => "Pen (P)",
        Tool.Marker => "Marker (M)",
        Tool.Line => "Line (L)",
        Tool.Arrow => "Arrow (A)",
        Tool.Rectangle => "Rectangle (R)",
        Tool.FilledRectangle => "Filled rectangle (F)",
        Tool.Ellipse => "Ellipse (O)",
        Tool.Triangle => "Triangle",
        Tool.Text => "Text (T)",
        _ => "Eraser (E)",
    };

    // A row of the group's tools level with its button, on the far side of the bar from the selection; flipped
    // to the near side when the monitor ends.
    public Rectangle FlyoutFor(ToolbarButton button, Rectangle selection, Rectangle monitor, int gap)
    {
        var area = Area(button);
        var width = ButtonSize * ToolsOf(button).Length;
        var outsideRight = Vertical.Left >= selection.Right;
        var x = outsideRight ? Vertical.Right + gap : Vertical.Left - gap - width;
        if (x < monitor.Left || x + width > monitor.Right)
        {
            x = outsideRight ? Vertical.Left - gap - width : Vertical.Right + gap;
        }

        return new Rectangle(Math.Clamp(x, monitor.Left, Math.Max(monitor.Left, monitor.Right - width)), area.Y, width, ButtonSize);
    }

    public static Tool? FlyoutHit(ToolbarButton button, Rectangle flyout, Point point, int buttonSize) =>
        flyout.Contains(point) ? ToolsOf(button)[(point.X - flyout.X) / buttonSize] : null;

    public static readonly ToolbarButton[] HorizontalButtons =
        [ToolbarButton.Undo, ToolbarButton.Pin, ToolbarButton.Copy, ToolbarButton.Save, ToolbarButton.Close];

    // Outside the selection when there is room on the monitor, else on the other side, else just inside it.
    public static Toolbars Place(Rectangle selection, Rectangle monitor, int button, int gap)
    {
        var vertical = new Size(button, button * VerticalButtons.Length);
        var x = selection.Right + gap;
        if (x + vertical.Width > monitor.Right)
        {
            x = selection.Left - gap - vertical.Width;
        }

        if (x < monitor.Left)
        {
            x = selection.Right - gap - vertical.Width;
        }

        var y = Math.Clamp(selection.Bottom - vertical.Height, monitor.Top, Math.Max(monitor.Top, monitor.Bottom - vertical.Height));

        var horizontal = new Size(button * HorizontalButtons.Length, button);
        var hy = selection.Bottom + gap;
        if (hy + horizontal.Height > monitor.Bottom)
        {
            hy = selection.Top - gap - horizontal.Height;
        }

        if (hy < monitor.Top)
        {
            hy = selection.Bottom - gap - horizontal.Height;
        }

        var hx = Math.Clamp(selection.Right - horizontal.Width, monitor.Left, Math.Max(monitor.Left, monitor.Right - horizontal.Width));

        return new Toolbars(
            new Rectangle(new Point(Math.Max(x, monitor.Left), y), vertical),
            new Rectangle(new Point(hx, Math.Max(hy, monitor.Top)), horizontal),
            button);
    }

    // Tool buttons describe the tool they currently stand for; a group says how to reach the others.
    public static string Tooltip(ToolbarButton button, Tool? shown = null) => button switch
    {
        _ when shown is { } tool && IsGroup(button) => $"{TooltipOf(tool)} · hold for more",
        _ when shown is { } tool => TooltipOf(tool),
        ToolbarButton.Color => "Color",
        ToolbarButton.Undo => "Undo (Ctrl+Z)",
        ToolbarButton.Pin => "Pin to screen",
        ToolbarButton.Copy => "Copy (Ctrl+C)",
        ToolbarButton.Save => "Save (Ctrl+S)",
        _ => "Close (Esc)",
    };

    public IEnumerable<(ToolbarButton Button, Rectangle Area)> Buttons()
    {
        for (var i = 0; i < VerticalButtons.Length; i++)
        {
            yield return (VerticalButtons[i], new Rectangle(Vertical.X, Vertical.Y + (i * ButtonSize), ButtonSize, ButtonSize));
        }

        for (var i = 0; i < HorizontalButtons.Length; i++)
        {
            yield return (HorizontalButtons[i], new Rectangle(Horizontal.X + (i * ButtonSize), Horizontal.Y, ButtonSize, ButtonSize));
        }
    }

    public ToolbarButton? HitTest(Point point)
    {
        foreach (var (button, area) in Buttons())
        {
            if (area.Contains(point))
            {
                return button;
            }
        }

        return null;
    }

    public bool Contains(Point point) => Vertical.Contains(point) || Horizontal.Contains(point);

    public Rectangle Area(ToolbarButton button) => Buttons().First(b => b.Button == button).Area;

    // Next to the hovered button, away from the selection; flipped when it would leave the monitor.
    public Rectangle TooltipFor(ToolbarButton button, Size size, Rectangle selection, Rectangle monitor, int gap)
    {
        var area = Area(button);
        int x, y;
        if (Array.IndexOf(VerticalButtons, button) >= 0)
        {
            var outsideRight = Vertical.Left >= selection.Right;
            x = outsideRight ? area.Right + gap : area.Left - gap - size.Width;
            if (x < monitor.Left || x + size.Width > monitor.Right)
            {
                x = outsideRight ? area.Left - gap - size.Width : area.Right + gap;
            }

            y = area.Top + ((area.Height - size.Height) / 2);
        }
        else
        {
            var below = Horizontal.Top >= selection.Bottom;
            y = below ? area.Bottom + gap : area.Top - gap - size.Height;
            if (y < monitor.Top || y + size.Height > monitor.Bottom)
            {
                y = below ? area.Top - gap - size.Height : area.Bottom + gap;
            }

            x = area.Left + ((area.Width - size.Width) / 2);
        }

        x = Math.Clamp(x, monitor.Left, Math.Max(monitor.Left, monitor.Right - size.Width));
        y = Math.Clamp(y, monitor.Top, Math.Max(monitor.Top, monitor.Bottom - size.Height));
        return new Rectangle(new Point(x, y), size);
    }
}

// Glyphs drawn on a 16-unit grid centred in each button, as ordinary shapes for the rasterizer.
internal static class ToolbarIcons
{
    private const float Grid = 16;

    public static IEnumerable<Shape> For(Tool tool, Rectangle area, uint color)
    {
        var (P, stroke, width) = Pen(area, color);
        Shape Stroke(params PointF[] points) => stroke(points);
        return tool switch
        {
            Tool.Pen => [Stroke(P(3, 13), P(3, 10.5f), P(11, 2.5f), P(13.5f, 5), P(5.5f, 13), P(3, 13)), Stroke(P(9.5f, 4), P(12, 6.5f))],
            Tool.Line => [Stroke(P(3, 13), P(13, 3))],
            Tool.Arrow => [Stroke(P(3, 13), P(13, 3)), Stroke(P(7, 3), P(13, 3), P(13, 9))],
            Tool.Rectangle => [Stroke(P(2.5f, 4), P(13.5f, 4), P(13.5f, 12), P(2.5f, 12), P(2.5f, 4))],
            Tool.FilledRectangle => [new Shape(Tool.FilledRectangle, color, width, [P(2, 3.5f), P(14, 12.5f)])],
            Tool.Ellipse => [new Shape(Tool.Ellipse, color, width, [P(2, 3.5f), P(14, 12.5f)])],
            Tool.Triangle => [new Shape(Tool.Triangle, color, width, [P(2, 2.5f), P(14, 13)])],
            Tool.Marker => [new Shape(Tool.Marker, color, width, [P(3, 12), P(13, 12)]), Stroke(P(5, 9), P(11, 3))],
            Tool.Text => [Stroke(P(3, 3), P(13, 3)), Stroke(P(8, 3), P(8, 13))],
            _ => [Stroke(P(6, 13), P(2.5f, 9.5f), P(9, 3), P(13.5f, 7.5f), P(8, 13), P(6, 13)), Stroke(P(5, 7), P(9.5f, 11.5f)), Stroke(P(8, 13), P(14, 13))],
        };
    }

    public static IEnumerable<Shape> For(ToolbarButton button, Rectangle area, uint color)
    {
        var (P, stroke, _) = Pen(area, color);
        Shape Stroke(params PointF[] points) => stroke(points);
        return button switch
        {
            ToolbarButton.Undo => [Stroke(P(4, 6), P(10, 6), P(12.5f, 7), P(13.5f, 9.5f), P(12.5f, 12), P(10, 13), P(6, 13)), Stroke(P(7, 3), P(4, 6), P(7, 9))],
            ToolbarButton.Pin => [Stroke(P(5.5f, 2.5f), P(10.5f, 2.5f)), Stroke(P(6.5f, 2.5f), P(6.5f, 7.5f), P(4, 9.5f), P(12, 9.5f), P(9.5f, 7.5f), P(9.5f, 2.5f)), Stroke(P(8, 9.5f), P(8, 14))],
            ToolbarButton.Copy => [Stroke(P(5.5f, 5.5f), P(13, 5.5f), P(13, 13), P(5.5f, 13), P(5.5f, 5.5f)), Stroke(P(3, 10.5f), P(3, 3), P(10.5f, 3))],
            ToolbarButton.Save => [Stroke(P(8, 2), P(8, 10)), Stroke(P(4.5f, 6.5f), P(8, 10), P(11.5f, 6.5f)), Stroke(P(3, 10), P(3, 13.5f), P(13, 13.5f), P(13, 10))],
            ToolbarButton.Close => [Stroke(P(4, 4), P(12, 12)), Stroke(P(12, 4), P(4, 12))],
            _ => [], // tool buttons draw their tool; Color is a filled swatch, painted by the renderer
        };
    }

    // The small corner triangle that marks a group button, like Photoshop's.
    public static Shape GroupMark(Rectangle area, uint color)
    {
        var size = MathF.Max(3, area.Width / 6f);
        float right = area.Right - 2, bottom = area.Bottom - 2;
        return new Shape(Tool.FilledRectangle, color, 1, [new(right, bottom - size), new(right, bottom), new(right - size, bottom)]);
    }

    private static (Func<float, float, PointF> P, Func<PointF[], Shape> Stroke, int Width) Pen(Rectangle area, uint color)
    {
        var unit = area.Width * 0.6f / Grid;
        var originX = area.X + ((area.Width - (Grid * unit)) / 2);
        var originY = area.Y + ((area.Height - (Grid * unit)) / 2);
        var width = Math.Max(1, (int)MathF.Round(unit * 1.5f));
        return ((x, y) => new PointF(originX + (x * unit), originY + (y * unit)), points => new Shape(Tool.Pen, color, width, points), width);
    }
}