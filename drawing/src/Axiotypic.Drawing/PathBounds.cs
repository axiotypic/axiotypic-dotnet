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

            // Measure from the nearer end. A position close to 1 loses digits.
            var (near, far, part) = Math.Abs(after) < Math.Abs(before) ? (end, start, after) : (start, end, before);
            var t = part / (before + after);
            if (t > 0 && !IsInside(Mix(Mix(near, control, t), Mix(control, far, t), t), near, control, far))
            {
                if (CanWiden(t, near, control, far)
                    && TryHeight(
                        t,
                        near,
                        WideNumber.Difference(control, near) * 2,
                        WideNumber.Difference(near, control) + WideNumber.Difference(far, control),
                        default,
                        out _) is { } height)
                {
                    Include(height);
                }
                else
                {
                    // Substituting the exact t gives (near × far - control²) / (near + far - 2 × control).
                    var a = Outward.ToWhole(near);
                    var b = Outward.ToWhole(control);
                    var c = Outward.ToWhole(far);
                    Include(TurnHeight((a * c) - (b * b), a + c - (2 * b)));
                }
            }

            IncludeDeparture(near, control);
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
                var middle = control1 < start ? Turn.Minimum : Turn.Maximum;
                bounds.IncludeCubicAt(0.5, middle, start, control1, control2, end);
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

            var (square, product) = (d1 * d1, d0 * d2);
            var discriminant = square - product;
            if (discriminant < 0)
            {
                // Each difference can be off by 2^-53 of it, and each product by three times that.
                if (discriminant < -1e-15 * (square + Math.Abs(product)))
                {
                    return bounds;
                }

                // Rounding may have hidden two turns that are very close together.
                discriminant = 0;
            }

            // At a flat end the discriminant is just d1 squared, which can round to zero even when d1 matters.
            var root = d0 == 0 || d2 == 0 ? Math.Abs(d1) : Math.Sqrt(discriminant);

            // Measure from both ends to keep the digits of a turn near either one. Reversing the curve reverses
            // and negates the differences, leaving their scale and the discriminant unchanged.
            bounds.IncludeCubicTurns(d0, d1, d2, root, start, control1, control2, end);
            bounds.IncludeCubicTurns(-d2, -d1, -d0, root, end, control2, control1, start);
            return bounds;
        }

        private void IncludeCubicTurns(
            double d0, double d1, double d2, double root, double start, double control1, double control2, double end)
        {
            // Solve a t² + 2 b t + d0 = 0. Adding numbers of the same sign in q avoids losing digits, and the second
            // root stays right when a is zero.
            var a = d0 - (2 * d1) + d2;
            var b = d1 - d0;
            var q = -(b + Math.CopySign(root, b));

            // The curvature a t + b is q + b at the first root, which has the opposite sign to b.
            var (first, second) = root == 0 ? (Turn.Either, Turn.Either)
                : double.IsNegative(b) ? (Turn.Minimum, Turn.Maximum)
                : (Turn.Maximum, Turn.Minimum);
            IncludeCubicAt(q / a, first, start, control1, control2, end);
            IncludeCubicAt(d0 / q, second, start, control1, control2, end);
        }

        private void IncludeCubicAt(
            double t, Turn turn, double start, double control1, double control2, double end)
        {
            // Infinity and NaN fail this. The two directions overlap, so rounding cannot lose a turn in the middle.
            if (t is not (> 0 and < 0.51))
            {
                return;
            }

            var between = Mix(control1, control2, t);
            var estimate = Mix(Mix(Mix(start, control1, t), between, t), Mix(between, Mix(control2, end, t), t), t);
            if (IsInside(estimate, start, control1, control2, end))
            {
                return;
            }

            if (CanWiden(t, start, control1, control2, end))
            {
                // Write the height as start + 3c t + 3b t² + a t³.
                var c = WideNumber.Difference(control1, start);
                var middle = WideNumber.Difference(control2, control1);
                var b = middle + WideNumber.Difference(start, control1);
                var a = WideNumber.Difference(end, start) + (middle * -3);
                if (TryHeight(t, start, c * 3, b * 3, a, out turn) is { } height)
                {
                    Include(height);
                    return;
                }
            }

            IncludeCubicTurnExactly(start, control1, control2, end, turn);
        }

        /// <summary>Says whether a turn is inside the range so far, given its height in ordinary arithmetic.</summary>
        private readonly bool IsInside(double estimate, double first, double second, double third, double fourth = 0)
        {
            // Rounding in the interpolation is less than 20 × 2^-53 of the largest coordinate, unless a step is
            // subnormal. The error in t has far less effect, because the curve is level at the turn.
            // Most turns in a long path need no more than this.
            var largest = Math.Max(
                Math.Max(Math.Abs(first), Math.Abs(second)), Math.Max(Math.Abs(third), Math.Abs(fourth)));
            var margin = largest * 1e-14;
            return largest > 1e-290 && estimate - margin > Minimum && estimate + margin < Maximum;
        }

        /// <summary>Says whether no step of <see cref="TryHeight"/> can overflow or underflow.</summary>
        private static bool CanWiden(double t, double first, double second, double third, double fourth = 0)
        {
            // Each coordinate is then a multiple of 2^-552 and t of 2^-152, so a coordinate times t³ is a multiple of
            // 2^-1008. Every product and every digit that rounding takes from one is a whole number of those units.
            return t >= 1e-30 && HasRoom(first) && HasRoom(second) && HasRoom(third) && HasRoom(fourth);

            static bool HasRoom(double value)
            {
                return Math.Abs(value) is 0 or (> 1e-150 and < 1e300);
            }
        }

        /// <summary>Finds the height of the turn near t, rounded outward, or no value if that is in doubt.</summary>
        /// <remarks>The height at t is <c>p0 + p1 t + p2 t² + p3 t³</c>.</remarks>
        private static double? TryHeight(
            double t, double p0, WideNumber p1, WideNumber p2, WideNumber p3, out Turn turn)
        {
            // Horner's method gives the height, the slope and half the curvature together.
            var height2 = (p3 * t) + p2;
            var height1 = (height2 * t) + p1;
            var height = (height1 * t) + p0;
            var slope2 = (p3 * t) + height2;
            var slope = (slope2 * t) + height1;
            var halfCurvature = (p3 * t) + slope2;

            // The rounded t is not quite at the turn. By the Newton-Kantorovich theorem, a slope of zero lies within
            // 2 |slope| / |curvature| when |slope| × |third derivative| is at most half the square of the curvature.
            // The slope only falls on the way there, so the height changes by at most the slope times that distance.
            // The limits here are half as large, which leaves room for their own rounding.
            var steepest = slope.Limit;
            var bend = Math.Abs(halfCurvature.High) - Math.Abs(halfCurvature.Low) - halfCurvature.Error;
            if (!(bend > 0) || 6 * p3.Limit * (steepest / bend) > bend)
            {
                turn = Turn.Either;
                return null;
            }

            // Turn a maximum over, so that the height to find is always a minimum that rounds down.
            turn = halfCurvature.High > 0 ? Turn.Minimum : Turn.Maximum;
            var sign = halfCurvature.High > 0 ? 1 : -1;
            var (high, low) = (sign * height.High, sign * height.Low);
            var error = height.Error * (1 + 1e-9);
            var drop = steepest * (steepest / bend);
            if (steepest > 0 && drop < 1e-300)
            {
                // The drop itself could have lost its digits.
                return null;
            }

            var fall = error + (drop * (1 + 1e-9));
            if (low >= fall)
            {
                return sign * high;
            }

            // The turn is below the nearest double. If it is also above the next one, round down to that.
            var next = Math.BitDecrement(high);
            return low < -error && low - fall > (next - high) * (1 - 1e-9) ? sign * next : null;
        }

        private void IncludeCubicTurnExactly(
            double start, double control1, double control2, double end, Turn turn)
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

            // At a turn, a × t + b = ±√r. Its sign is the sign of the curvature.
            var r = (b * b) - (a * c);
            if (r.Sign <= 0)
            {
                // The slope never changes sign, so the ends set the range. Rounding made this look like a turn.
                return;
            }

            if (a.IsZero)
            {
                // A quadratic written as a cubic turns at -c / (2b).
                Include(TurnHeight(((4 * b * d) - (3 * c * c)) << unit, 4 * b));
                return;
            }

            // Substituting into the height gives (center ∓ √(4r³)) / a², with the minus sign for a minimum.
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
            if (turn != Turn.Maximum)
            {
                Include(TurnHeight((center - radius) << unit, divisor));
            }

            if (turn != Turn.Minimum)
            {
                Include(-TurnHeight((-center - radius) << unit, divisor));
            }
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

        private readonly bool Contains(double value)
        {
            return value >= Minimum && value <= Maximum;
        }

        private static double Mix(double first, double second, double t)
        {
            return ((1 - t) * first) + (t * second);
        }
    }

    /// <summary>The kind of turn that a position belongs to.</summary>
    private enum Turn
    {
        /// <summary>Rounding hides which of two very close turns this is.</summary>
        Either,
        Minimum,
        Maximum,
    }
}
