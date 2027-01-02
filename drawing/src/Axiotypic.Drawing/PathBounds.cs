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
        private const int HalfPrecision = 26;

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
            var a = start * scale;
            var b = control * scale;
            var c = end * scale;
            var before = a - b;
            var after = c - b;
            var (near, part) = Math.Abs(after) < Math.Abs(before) ? (c, after) : (a, before);
            var denominator = before + after;
            var square = part * part;

            // The displacement from the nearer end is -part² / denominator. Check that the
            // numerator and denominator are exact before rounding the quotient outward.
            if (double.IsNormal(square) && Outward.ProductError(part, part, square) == 0
                && Outward.LostInSum(a, -b, before) == 0 && Outward.LostInSum(c, -b, after) == 0
                && Outward.LostInSum(before, after, denominator) == 0
                && (scale > 1 || (a * 4 == start && b * 4 == control && c * 4 == end)))
            {
                var offset = -square / denominator;
                var height = near + offset;
                // Use the exact formula if cancellation would magnify the error or the displacement lost precision.
                if (double.IsNormal(offset) && Math.Abs(height) * 4 >= Math.Abs(near))
                {
                    // A product below the square means division rounded the displacement toward zero.
                    if (Outward.ProductError(-offset, denominator, square) < 0)
                    {
                        offset = offset < 0 ? Math.BitDecrement(offset) : Math.BitIncrement(offset);
                    }

                    IncludeTurn(near, offset, scale);
                    return;
                }
            }

            Include(QuadraticTurn(start, control, end));
        }

        private static double QuadraticTurn(double start, double control, double end)
        {
            // The height at the turn is (a × c - b²) / (a + c - 2b). Cancel the common power
            // of two before multiplying and restore it in the numerator.
            var a = Outward.ToWhole(start);
            var b = Outward.ToWhole(control);
            var c = Outward.ToWhole(end);
            var unit = (int)BigInteger.TrailingZeroCount(a | b | c);
            a >>= unit;
            b >>= unit;
            c >>= unit;
            return TurnHeight(((a * c) - (b * b)) << unit, a + c - (2 * b));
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
            var largest = Math.Max(Math.Max(Math.Abs(y0), Math.Abs(y1)), Math.Max(Math.Abs(y2), Math.Abs(y3)));
            if (origin == 0 && Math.Abs(offset) * (1 << HalfPrecision) < largest)
            {
                // When half the bits cancel, even evaluating at a rounded root can miss the turn.
                // Use the original heights because scaling for the slopes can erase a subnormal endpoint.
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
            // Use the largest power of two that keeps every height whole. In units of double.Epsilon,
            // ordinary heights would have more than a thousand bits.
            var (y0, y1) = (Outward.ToWhole(start), Outward.ToWhole(control1));
            var (y2, y3) = (Outward.ToWhole(control2), Outward.ToWhole(end));
            var unit = (int)BigInteger.TrailingZeroCount(y0 | y1 | y2 | y3);

            // Write the height as a t³ + 3b t² + 3c t + d.
            var d = y0 >> unit;
            var c = (y1 >> unit) - d;
            var b = (y2 >> unit) - d - (2 * c);
            var a = (y3 >> unit) - d - (3 * (b + c));

            if (a.IsZero)
            {
                // A quadratic written as a cubic turns at -c / (2b).
                return b.IsZero ? null : TurnHeight(((4 * b * d) - (3 * c * c)) << unit, 4 * b);
            }

            // At a turn, a × t + b = ±√r. Its sign is the sign of the curvature. Substituting
            // into the height gives (center ∓ √(4r³)) / a², with the minus sign for a minimum.
            var r = (b * b) - (a * c);
            if (r.Sign <= 0 || curvature == 0)
            {
                return null;
            }

            var center = (a * ((a * d) - (b * c))) + (2 * b * r);
            var divisor = a * a;

            // Rounding the square root up moves either turn outward. center² - 4r³ is a whole multiple of a²,
            // so a turn that is not zero is at least 1 / (2|center| + |a|) units high. These extra bits keep
            // the error below the last bit of such a height, or below double.Epsilon.
            var extra = (int)Math.Clamp(
                Math.Max(center.GetBitLength(), a.GetBitLength()) - divisor.GetBitLength() + 56, 0, unit);
            var radius = CeilingSquareRoot((4 * r * r * r) << (2 * extra));
            center <<= extra;
            divisor <<= extra;
            return curvature > 0
                ? TurnHeight((center - radius) << unit, divisor)
                : -TurnHeight((-center - radius) << unit, divisor);
        }

        private static BigInteger CeilingSquareRoot(BigInteger value)
        {
            // Integer Newton iteration from above stops at the floor of the square root.
            var root = BigInteger.One << (int)((value.GetBitLength() + 1) / 2);
            while (true)
            {
                var next = (root + (value / root)) >> 1;
                if (next >= root)
                {
                    return root * root == value ? root : root + 1;
                }

                root = next;
            }
        }

        private static double TurnHeight(BigInteger numerator, BigInteger denominator)
        {
            // Keep all 53 bits that fit in a double. The bit lengths alone can overestimate the
            // exponent by one when the divisor has the larger significand.
            var magnitude = BigInteger.Abs(numerator);
            var divisor = BigInteger.Abs(denominator);
            var shift = (int)Math.Max(0, magnitude.GetBitLength() - divisor.GetBitLength() - 52);
            if (shift > 0 && magnitude < (divisor << (shift + 52)))
            {
                shift--;
            }

            // The quotient is in units of double.Epsilon. A positive denominator gives a minimum,
            // so rounding down before restoring the denominator's sign rounds either turn outward.
            var quotient = BigInteger.DivRem(numerator, divisor << shift, out var remainder);
            if (remainder.Sign < 0)
            {
                quotient--;
            }

            return denominator.Sign * Math.ScaleB((double)quotient, shift - 1074);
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
