// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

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
            // Take each curve's points as one span so a single length check covers them all.
            switch (command)
            {
                case PathCommand.Move:
                case PathCommand.Line:
                    start = points[0];
                    x.Include(start.X);
                    y.Include(start.Y);
                    points = points[1..];
                    break;
                case PathCommand.Quadratic:
                    var quadratic = points[..2];
                    x.IncludeQuadratic(start.X, quadratic[0].X, quadratic[1].X);
                    y.IncludeQuadratic(start.Y, quadratic[0].Y, quadratic[1].Y);
                    start = quadratic[1];
                    points = points[2..];
                    break;
                case PathCommand.Cubic:
                    var cubic = points[..3];
                    x.IncludeCubic(start.X, cubic[0].X, cubic[1].X, cubic[2].X);
                    y.IncludeCubic(start.Y, cubic[0].Y, cubic[1].Y, cubic[2].Y);
                    start = cubic[2];
                    points = points[3..];
                    break;
                case PathCommand.Close:
                default:
                    break;
            }
        }

        return RectD.FromCorners(new(x.Minimum, y.Minimum), new(x.Maximum, y.Maximum));
    }

    /// <summary>The range of one coordinate.</summary>
    private struct Extent(double value)
    {
        private static readonly double s_slopeScale = Math.ScaleB(1, -500);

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
            if (Contains(control))
            {
                return;
            }

            // The curve turns back where its slope is zero. The control point is beyond both ends, so the two
            // differences have the same sign and the position is between 0 and 1.
            var scale = ScaleFor(start, control, end);
            var scaledControl = control * scale;
            var before = (start * scale) - scaledControl;
            var after = (end * scale) - scaledControl;

            // From the nearer end the turn is at t = part / (before + after), at height near - part × t.
            // Divide last so that rounding t cannot move an exact height across a clip. Divide first only
            // where squaring part would overflow or lose digits to underflow.
            var (near, far, part) = Math.Abs(after) < Math.Abs(before) ? (end, start, after) : (start, end, before);
            if (part != 0)
            {
                var denominator = before + after;
                var square = part * part;
                var offset = double.IsNormal(square) ? -square / denominator : -part * (part / denominator);
                var scaledNear = near * scale;
                var height = scaledNear + offset;
                if (NeedsOriginalHeights(height, scale, near, 4))
                {
                    Include(QuadraticTurnNearZero(near, control, far));
                }
                else
                {
                    IncludeTurn(scaledNear, offset, scale);
                }
            }

            IncludeDeparture(near, control);
        }

        private static double QuadraticTurnNearZero(double near, double control, double far)
        {
            // Substituting the exact t gives (near × far - control²) / (near + far - 2 × control).
            // Scale the end heights near one, even when one is subnormal. Round the average exponent
            // down and give the remaining power of two to the near end so both products scale alike.
            // If the near end is zero, only the square needs scaling.
            var farExponent = Math.ILogB(far);
            var controlExponent = near == 0 ? Math.ILogB(control) : (Math.ILogB(near) + farExponent) >> 1;
            var nearExponent = (2 * controlExponent) - farExponent;
            var a = Math.ScaleB(near, -nearExponent);
            var b = Math.ScaleB(control, -controlExponent);
            var c = Math.ScaleB(far, -farExponent);

            // Kahan's difference of products recovers the rounding error in the square.
            // https://doi.org/10.1090/S0025-5718-2013-02679-8
            var square = b * b;
            var numerator = Math.FusedMultiplyAdd(a, c, -square) - Math.FusedMultiplyAdd(b, b, -square);
            var denominator = Math.ScaleB(near, -farExponent) + c - (2 * Math.ScaleB(control, -farExponent));
            var scaled = numerator / denominator;
            var result = Math.ScaleB(scaled, nearExponent);

            // Scaling back can round a subnormal turn inward, even to zero.
            var restored = Math.ScaleB(result, -nearExponent);
            return control < near && restored > scaled ? Math.BitDecrement(result)
                : control > near && restored < scaled ? Math.BitIncrement(result)
                : result;
        }

        internal void IncludeCubic(double start, double control1, double control2, double end)
        {
            Include(end);

            // A cubic is a weighted average of its ends and controls. If the path already spans them on
            // this axis, no turn can extend the range.
            if (!Contains(control1) || !Contains(control2))
            {
                // Pass a copy so the JIT can keep the running bounds in registers in the command loop.
                this = WithCubicTurns(this, start, control1, control2, end);
                IncludeDeparture(start, control1 == start ? control2 : control1);
                IncludeDeparture(end, control2 == end ? control1 : control2);
            }
        }

        private void IncludeDeparture(double end, double control)
        {
            // The first distinct control sets the direction away from the end. Even if the turn position rounds
            // to zero or interpolation rounds back to the end, the curve extends beyond it.
            if (Minimum == end && control < end)
            {
                Minimum = Math.BitDecrement(end);
            }
            else if (Maximum == end && control > end)
            {
                Maximum = Math.BitIncrement(end);
            }
        }

        private static Extent WithCubicTurns(Extent bounds, double start, double control1, double control2, double end)
        {
            var scale = ScaleFor(start, control1, control2, end);

            // When the ends match and the controls match, the slope is proportional to 1 - 2t.
            if (start == end && control1 == control2)
            {
                bounds.IncludeCubicAt(0.5, start, control1, control2, end, scale);
                return bounds;
            }

            // The slope is d0(1-t)² + 2 d1 t(1-t) + d2 t², up to a constant. Scaling a large slope down to 1
            // can erase a small one. At 2^500 the discriminant still fits, even if its two products add.
            var d0 = (control1 * scale) - (start * scale);
            var d1 = (control2 * scale) - (control1 * scale);
            var d2 = (end * scale) - (control2 * scale);
            var largest = Math.Max(Math.Abs(d0), Math.Max(Math.Abs(d1), Math.Abs(d2)));
            var divisor = largest > 1 ? largest * s_slopeScale : largest;
            (d0, d1, d2) = (d0 / divisor, d1 / divisor, d2 / divisor);

            var discriminant = (d1 * d1) - (d0 * d2);
            if (discriminant < 0)
            {
                return bounds;
            }

            // At a flat end the discriminant is just d1 squared, which can round to zero even when d1 matters.
            var root = d0 == 0 || d2 == 0 ? Math.Abs(d1) : Math.Sqrt(discriminant);

            // Measure from both ends to keep the digits of a turn near either one. Reversing the curve reverses
            // and negates the differences, leaving their scale and the discriminant unchanged.
            var (first, second) = TurnPositions(d0, d1, d2, root);
            bounds.IncludeCubicAt(first, start, control1, control2, end, scale);
            bounds.IncludeCubicAt(second, start, control1, control2, end, scale);
            (first, second) = TurnPositions(-d2, -d1, -d0, root);
            bounds.IncludeCubicAt(first, end, control2, control1, start, scale);
            bounds.IncludeCubicAt(second, end, control2, control1, start, scale);
            return bounds;
        }

        private static (double First, double Second) TurnPositions(double d0, double d1, double d2, double root)
        {
            // Solve a t² + 2 b t + d0 = 0. Adding numbers of the same sign in q avoids losing digits, and the second
            // root stays right when a is zero.
            var a = d0 - (2 * d1) + d2;
            var b = d1 - d0;
            var q = -(b + Math.CopySign(root, b));
            return (q / a, d0 / q);
        }

        private void IncludeCubicAt(double t, double start, double control1, double control2, double end, double scale)
        {
            // Infinity and NaN fail this. The two directions overlap, so that rounding cannot lose a turn in the middle.
            if (t is not (> 0 and < 0.75))
            {
                return;
            }

            var origin = Origin(start, control1, control2, end) * scale;
            var y0 = (start * scale) - origin;
            var y1 = (control1 * scale) - origin;
            var y2 = (control2 * scale) - origin;
            var y3 = (end * scale) - origin;
            var middle = Mix(y1, y2, t);
            var left = Mix(Mix(y0, y1, t), middle, t);
            var right = Mix(middle, Mix(y2, y3, t), t);
            var offset = Mix(left, right, t);
            if (origin == 0 && NeedsOriginalHeights(offset, scale, start, 1e14))
            {
                var slope = y2 - y1;
                var curvature = Mix(slope - (y1 - y0), y3 - y2 - slope, t);
                if (CubicTurnNearZero(start, control1, control2, end, curvature) is { } turn)
                {
                    Include(turn);
                    return;
                }
            }

            IncludeTurn(origin, offset, scale);
        }

        private static double? CubicTurnNearZero(
            double start, double control1, double control2, double end, double curvature)
        {
            // Write the height in units of double.Epsilon as a t³ + 3b t² + 3c t + d.
            var d = Outward.ToWhole(start);
            var c = Outward.ToWhole(control1) - d;
            var b = Outward.ToWhole(control2) - d - (2 * c);
            var a = Outward.ToWhole(end) - d - (3 * (b + c));

            // At a turn of height y, the cubic minus y has a repeated root. Its discriminant gives
            // a²y² - 2Ny + D = 0. Thus D/(2N) is below a minimum for N > 0 and above a maximum for N < 0.
            var p = (a * c) - (b * b);
            var q = (a * d) - (b * c);
            var n = (a * q) - (2 * b * p);
            var discriminant = (q * q) - (4 * p * ((b * d) - (c * c)));
            // Use the bound only for the turn nearer zero, when dropping a²y² costs at most about one bit
            // of precision. This also covers a quadratic written as a cubic (a = 0).
            if (n.IsZero || n.Sign != Math.Sign(curvature)
                || (BigInteger.Abs(discriminant) * a * a << 50) > n * n)
            {
                return null;
            }

            // Keep a quotient that fits exactly in a double, rounding down before restoring the sign of N.
            var denominator = 2 * BigInteger.Abs(n);
            var shift = (int)Math.Max(0, BigInteger.Abs(discriminant).GetBitLength() - denominator.GetBitLength() - 52);
            var quotient = BigInteger.DivRem(discriminant, denominator << shift, out var remainder);
            if (remainder.Sign < 0)
            {
                quotient--;
            }

            return n.Sign * Math.ScaleB((double)quotient, shift - 1074);
        }

        private static bool NeedsOriginalHeights(double height, double scale, double start, double factor)
        {
            // Use the scaled quadratic formula after losing two bits to cancellation. Reserve the costlier
            // integer cubic formula for near-total cancellation. Compare in the original units because
            // quartering can erase a tiny endpoint. It can also round the turn inward even if the start is zero.
            return Math.Abs(height) * (factor / scale) < Math.Abs(start) || (scale < 1 && !double.IsNormal(height));
        }

        private void IncludeTurn(double origin, double offset, double scale)
        {
            // A turn smaller than a step of a double must still leave room for ink after clipping.
            var value = offset < 0 ? Outward.AddDown(origin, offset) : Outward.AddUp(origin, offset);
            Include(scale < 1 ? value * 4
                : offset < 0 ? Outward.MultiplyDown(value, 1 / scale)
                : Outward.MultiplyUp(value, 1 / scale));
        }

        private static double ScaleFor(double start, double first, double second, double end = 0)
        {
            // Quartering keeps sums of two differences finite. If a single step at that scale could be
            // subnormal, shift up by the 53 bits of a double and the two bits that quartering would lose.
            const double Enlarge = 1L << 55;

            // If either pair gives a normal result, so does the largest magnitude on this axis.
            // Check the start and first control together because either one can be zero.
            var firstPair = Math.Max(Math.Abs(start), Math.Abs(first));
            if (double.IsNormal(firstPair / Enlarge))
            {
                return 0.25;
            }

            var secondPair = Math.Max(Math.Abs(second), Math.Abs(end));
            return double.IsNormal(secondPair / Enlarge) ? 0.25 : Enlarge;
        }

        private static double Origin(double start, double first, double second, double end)
        {
            // Measure from the start so that a small turn far from zero survives interpolation. Where coordinates
            // have opposite signs, subtracting the start could instead lose a small result near zero.
            return (start >= 0 && first >= 0 && second >= 0 && end >= 0)
                || (start <= 0 && first <= 0 && second <= 0 && end <= 0) ? start : 0;
        }

        private readonly bool Contains(double value)
        {
            return value >= Minimum && value <= Maximum;
        }

        private static double Mix(double first, double second, double t)
        {
            return ((1 - t) * first) + (t * second);
        }
    }
}
