using Darkshot.Annotations;
using System.Drawing;

namespace Darkshot.Tests.Annotations;

public sealed class StrokeSmootherTests
{
    [Test]
    public void Points_ShakySlowLine_IsMuchStraighterThanTheInput()
    {
        var smoother = new StrokeSmoother(new PointF(0, 100), 40);
        for (var x = 1; x <= 300; x++)
        {
            smoother.Add(new PointF(x, 100 + (x % 4 < 2 ? 2 : -2)));
        }

        // The last stretch follows the pointer itself.
        Assert.That(smoother.Points.Where(p => p.X < 270).Max(p => MathF.Abs(p.Y - 100)), Is.LessThan(0.75f));
    }

    [Test]
    public void Points_FastCurve_HasNoVisibleCorners()
    {
        var smoother = new StrokeSmoother(new PointF(200, 100), 40);
        for (var i = 1; i <= 12; i++)
        {
            smoother.Add(OnCircle(i * MathF.PI / 6));
        }

        var points = smoother.Points;
        var turns = Enumerable.Range(1, points.Length - 2).Select(i => Turn(points[i - 1], points[i], points[i + 1]));

        Assert.That(turns.Max(), Is.LessThan(12), "degrees; the mouse points themselves turn 30 at a time");
    }

    [Test]
    public void Add_AnyMove_ReportsEverythingThatChanged()
    {
        var smoother = new StrokeSmoother(new PointF(200, 100), 12);
        for (var i = 1; i <= 80; i++)
        {
            var before = smoother.Points;

            var changed = smoother.Add(OnCircle(i * i * 0.002f));

            var area = RectangleF.FromLTRB(changed.Min(p => p.X) - 0.01f, changed.Min(p => p.Y) - 0.01f, changed.Max(p => p.X) + 0.01f, changed.Max(p => p.Y) + 0.01f);
            var after = smoother.Points;
            Assert.That(before.Except(after).Concat(after.Except(before)).All(area.Contains), Is.True, $"move {i}");
        }
    }

    [Test]
    public void Points_PointerBarelyMoved_StillReachThePointer()
    {
        var smoother = new StrokeSmoother(new PointF(10, 10), 80);

        smoother.Add(new PointF(12, 11));

        Assert.That(smoother.Points[^1], Is.EqualTo(new PointF(12, 11)));
    }

    private static PointF OnCircle(float angle) => new(100 + (100 * MathF.Cos(angle)), 100 + (100 * MathF.Sin(angle)));

    private static float Turn(PointF a, PointF b, PointF c)
    {
        var turn = MathF.Abs(MathF.Atan2(c.Y - b.Y, c.X - b.X) - MathF.Atan2(b.Y - a.Y, b.X - a.X)) * 180 / MathF.PI;
        return MathF.Min(turn, 360 - turn);
    }
}