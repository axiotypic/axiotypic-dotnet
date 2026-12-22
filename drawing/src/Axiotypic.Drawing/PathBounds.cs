// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing;

/// <summary>Measures how far a path reaches, including the parts of a curve that pass beyond its ends.</summary>
internal static class PathBounds
{
    internal static RectD? Measure(ReadOnlySpan<PathCommand> commands, ReadOnlySpan<PointD> points)
    {
        if (points.IsEmpty)
        {
            return null;
        }

        var x = new Extent(points[0].X);
        var y = new Extent(points[0].Y);
        var start = points[0];
        foreach (var command in commands)
        {
            switch (command)
            {
                case PathCommand.Move:
                case PathCommand.Line:
                    x.Include(points[0].X);
                    y.Include(points[0].Y);
                    start = Take(ref points, 1);
                    break;
                case PathCommand.Quadratic:
                    x.IncludeQuadratic(start.X, points[0].X, points[1].X);
                    y.IncludeQuadratic(start.Y, points[0].Y, points[1].Y);
                    start = Take(ref points, 2);
                    break;
                case PathCommand.Cubic:
                    x.IncludeCubic(start.X, points[0].X, points[1].X, points[2].X);
                    y.IncludeCubic(start.Y, points[0].Y, points[1].Y, points[2].Y);
                    start = Take(ref points, 3);
                    break;
                case PathCommand.Close:
                default:
                    break;
            }
        }

        return RectD.FromCorners(new(x.Minimum, y.Minimum), new(x.Maximum, y.Maximum));
    }

    /// <summary>Skips the points of one command and returns the last of them, where the next command starts.</summary>
    private static PointD Take(ref ReadOnlySpan<PointD> points, int count)
    {
        var end = points[count - 1];
        points = points[count..];
        return end;
    }

    /// <summary>The range of one coordinate.</summary>
    private struct Extent(double value)
    {
        internal double Minimum { get; private set; } = value;

        internal double Maximum { get; private set; } = value;

        internal void Include(double value)
        {
            Minimum = Math.Min(Minimum, value);
            Maximum = Math.Max(Maximum, value);
        }

        internal void IncludeQuadratic(double start, double control, double end)
        {
            Include(end);
            if (IsBetween(control, start, end))
            {
                return;
            }

            // The curve turns back where its slope is zero. The control point is beyond both ends, so the two
            // differences have the same sign and the position is between 0 and 1. A quarter of each number keeps
            // the sums finite.
            var before = (start / 4) - (control / 4);
            var after = (end / 4) - (control / 4);

            // Measure from the nearer end. A position close to 1 loses digits, and a large coordinate at the far end
            // would multiply that error.
            var (near, part) = Math.Abs(after) < Math.Abs(before) ? (end, after) : (start, before);
            var t = part / (before + after);
            if (t > 0)
            {
                Include(Mix(near, control, t));
            }
        }

        internal void IncludeCubic(double start, double control1, double control2, double end)
        {
            Include(end);
            if (IsBetween(control1, start, end) && IsBetween(control2, start, end))
            {
                return;
            }

            // Look from both ends, for the same reason as above.
            IncludeTurnsNearStart(start, control1, control2, end);
            IncludeTurnsNearStart(end, control2, control1, start);
        }

        private void IncludeTurnsNearStart(double start, double control1, double control2, double end)
        {
            // The slope is d0(1-t)² + 2 d1 t(1-t) + d2 t², up to a constant. Dividing by the largest of the three
            // keeps the squares finite.
            var d0 = (control1 / 4) - (start / 4);
            var d1 = (control2 / 4) - (control1 / 4);
            var d2 = (end / 4) - (control2 / 4);
            var largest = Math.Max(Math.Abs(d0), Math.Max(Math.Abs(d1), Math.Abs(d2)));
            (d0, d1, d2) = (d0 / largest, d1 / largest, d2 / largest);

            // Solve a t² + 2 b t + d0 = 0. Adding numbers of the same sign in q avoids losing digits, and the second
            // root stays right when a is zero.
            var a = d0 - (2 * d1) + d2;
            var b = d1 - d0;
            var discriminant = (d1 * d1) - (d0 * d2);
            if (discriminant < 0)
            {
                return;
            }

            var q = -(b + Math.CopySign(Math.Sqrt(discriminant), b));
            IncludeCubicAt(q / a, start, control1, control2, end);
            IncludeCubicAt(d0 / q, start, control1, control2, end);
        }

        private void IncludeCubicAt(double t, double start, double control1, double control2, double end)
        {
            // Infinity and NaN fail this. The two directions overlap, so that rounding cannot lose a turn in the middle.
            if (t is not (> 0 and < 0.75))
            {
                return;
            }

            var middle = Mix(control1, control2, t);
            var left = Mix(Mix(start, control1, t), middle, t);
            var right = Mix(middle, Mix(control2, end, t), t);
            Include(Mix(left, right, t));
        }

        private static bool IsBetween(double value, double first, double second)
        {
            return value >= Math.Min(first, second) && value <= Math.Max(first, second);
        }

        private static double Mix(double first, double second, double t)
        {
            return ((1 - t) * first) + (t * second);
        }
    }
}
