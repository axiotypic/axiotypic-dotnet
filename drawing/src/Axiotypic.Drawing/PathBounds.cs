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
                var nearest = double.NaN;
                if (CanWiden(t, near, control, far)
                    && TryHeight(
                        t,
                        near,
                        WideNumber.Difference(control, near) * 2,
                        WideNumber.Difference(near, control) + WideNumber.Difference(far, control),
                        default,
                        out nearest) is { } height)
                {
                    Include(height);
                }
                else if (IsQuadraticTurn(nearest, near, control, far))
                {
                    Include(nearest);
                }
                else
                {
                    Include(QuadraticTurn(start, control, end));
                }
            }

            IncludeDeparture(near, control);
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
            if (!bounds.TryIncludeCubicTurns(start, control1, control2, end))
            {
                bounds.IncludeCubicTurnsExactly(start, control1, control2, end);
            }

            return bounds;
        }

        /// <summary>Includes the turns of a cubic, unless rounding could hide one or leave it in doubt.</summary>
        private bool TryIncludeCubicTurns(double start, double control1, double control2, double end)
        {
            // When the ends match and the controls match, the slope is proportional to 1 - 2t.
            if (start == end && control1 == control2)
            {
                return TryIncludeCubicAt(0.5, start, control1, control2, end);
            }

            // The slope is d0(1-t)² + 2 d1 t(1-t) + d2 t², up to a constant.
            var scale = ScaleFor(start, control1, control2, end);
            var (y0, y1, y2, y3) = (start * scale, control1 * scale, control2 * scale, end * scale);
            var (d0, d1, d2) = (y1 - y0, y2 - y1, y3 - y2);
            var largest = Math.Max(Math.Abs(d0), Math.Max(Math.Abs(d1), Math.Abs(d2)));

            // Scaling can take digits from a very small coordinate. A difference that is tiny beside the largest one
            // can vanish when they are divided or multiplied below. Either could hide a turn.
            if (y0 / scale != start || y1 / scale != control1 || y2 / scale != control2 || y3 / scale != end
                || !IsClear(d0, largest) || !IsClear(d1, largest) || !IsClear(d2, largest))
            {
                return false;
            }

            (d0, d1, d2) = (d0 / largest, d1 / largest, d2 / largest);
            var (square, product) = (d1 * d1, d0 * d2);
            var discriminant = square - product;
            if (discriminant < 0)
            {
                // Each difference can be off by 2 × 2^-53 of it, and each product by 5 × 2^-53.
                if (discriminant < -1e-15 * (square + Math.Abs(product)))
                {
                    return true;
                }

                // Rounding may have hidden two turns that are very close together.
                discriminant = 0;
            }

            // Measure from both ends to keep the digits of a turn near either one. Reversing the curve reverses
            // and negates the differences, leaving the discriminant unchanged.
            var root = Math.Sqrt(discriminant);
            return TryIncludeCubicTurns(d0, d1, d2, root, start, control1, control2, end)
                && TryIncludeCubicTurns(-d2, -d1, -d0, root, end, control2, control1, start);

            static bool IsClear(double difference, double largest)
            {
                return difference == 0 || Math.Abs(difference) > 1e-140 * largest;
            }
        }

        private bool TryIncludeCubicTurns(
            double d0, double d1, double d2, double root, double start, double control1, double control2, double end)
        {
            // Solve a t² + 2 b t + d0 = 0. Adding numbers of the same sign in q avoids losing digits, and the second
            // root stays right when a is zero.
            var a = d0 - (2 * d1) + d2;
            var b = d1 - d0;
            var q = -(b + Math.CopySign(root, b));
            return TryIncludeCubicAt(q / a, start, control1, control2, end)
                && TryIncludeCubicAt(d0 / q, start, control1, control2, end);
        }

        private bool TryIncludeCubicAt(double t, double start, double control1, double control2, double end)
        {
            // Infinity and NaN fail this. The two directions overlap, so rounding cannot lose a turn in the middle.
            if (t is not (> 0 and < 0.51))
            {
                return true;
            }

            var between = Mix(control1, control2, t);
            var estimate = Mix(Mix(Mix(start, control1, t), between, t), Mix(between, Mix(control2, end, t), t), t);
            if (IsInside(estimate, start, control1, control2, end))
            {
                return true;
            }

            if (!CanWiden(t, start, control1, control2, end))
            {
                return false;
            }

            // Write the height as start + 3c t + 3b t² + a t³.
            var c = WideNumber.Difference(control1, start);
            var middle = WideNumber.Difference(control2, control1);
            var b = middle + WideNumber.Difference(start, control1);
            var a = WideNumber.Difference(end, start) + (middle * -3);
            if (TryHeight(t, start, c * 3, b * 3, a, out _) is not { } height)
            {
                return false;
            }

            Include(height);
            return true;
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
        /// <remarks>
        /// The height at t is <c>p0 + p1 t + p2 t² + p3 t³</c>. The double nearest to it is <paramref name="nearest"/>.
        /// </remarks>
        private static double? TryHeight(
            double t, double p0, WideNumber p1, WideNumber p2, WideNumber p3, out double nearest)
        {
            // Horner's method gives the height, the slope and half the curvature together.
            var height2 = (p3 * t) + p2;
            var height1 = (height2 * t) + p1;
            var height = (height1 * t) + p0;
            nearest = height.High;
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
                return null;
            }

            // Turn a maximum over, so that the height to find is always a minimum that rounds down.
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

        /// <summary>Says whether a quadratic turns at exactly this height, or false if a step is not exact.</summary>
        private static bool IsQuadraticTurn(double height, double near, double control, double far)
        {
            // The turn is (near × far - control²) / (near + far - 2 × control) high. Measure every coordinate from the
            // height instead, and the turn is at zero when the first product equals the square.
            var (n, c, f) = (near - height, control - height, far - height);
            var (product, square) = (n * f, c * c);

            // The bounds keep the digits that rounding takes from each product clear of underflow and overflow.
            return product == square
                && square is > 1e-250 and < double.PositiveInfinity
                && Outward.LostInSum(near, -height, n) == 0
                && Outward.LostInSum(control, -height, c) == 0
                && Outward.LostInSum(far, -height, f) == 0
                && Math.FusedMultiplyAdd(n, f, -product) == Math.FusedMultiplyAdd(c, c, -square);
        }

        /// <summary>Includes the turns of a cubic between its ends, from whole numbers alone.</summary>
        private void IncludeCubicTurnsExactly(double start, double control1, double control2, double end)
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

            // The slope is a t² + 2 b t + c, up to a constant. If it is zero at an end, take its sign just inside.
            var first = !c.IsZero ? c.Sign : !b.IsZero ? b.Sign : a.Sign;
            var atEnd = a + (2 * b) + c;
            var rise = a + b;
            var last = !atEnd.IsZero ? atEnd.Sign : !rise.IsZero ? -rise.Sign : a.Sign;

            // With the same sign at both ends, there are two turns between them or none. For two, the slope must reach
            // the other sign at its own turn, t = -b / a, and that must be between the ends.
            var r = (b * b) - (a * c);
            if (first == last
                && (r.Sign <= 0 || a.Sign != first || b.Sign != -a.Sign || BigInteger.Abs(b) >= BigInteger.Abs(a)))
            {
                return;
            }

            if (a.IsZero)
            {
                // A quadratic written as a cubic turns at -c / (2b).
                Include(TurnHeight(((4 * b * d) - (3 * c * c)) << unit, 4 * b));
                return;
            }

            // At a turn, a t + b = ±√r, and its sign is the sign of the curvature. Substituting into the height gives
            // (center ∓ √(4r³)) / a², with the minus sign for a minimum.
            var center = (a * ((a * d) - (b * c))) + (2 * b * r);
            var square = 4 * r * r * r;
            if (first < 0 || first == last)
            {
                Include(LowerTurnHeight(center, square, a * a, unit));
            }

            if (first > 0 || first == last)
            {
                Include(-LowerTurnHeight(-center, square, a * a, unit));
            }
        }

        /// <summary>Finds <c>(center - √square) / divisor × 2^unit</c>, rounded down.</summary>
        private static double LowerTurnHeight(BigInteger center, BigInteger square, BigInteger divisor, int unit)
        {
            // The square root is between two whole numbers. Add bits until both give the same double. This always ends,
            // because a square root that is not whole is irrational, so the height is not a double.
            for (var extra = 64; ; extra *= 2)
            {
                var scaled = square << (2 * extra);
                var root = FloorSquareRoot(scaled);
                var height = TurnHeight(((center << extra) - root) << unit, divisor << extra);
                if (root * root == scaled
                    || height == TurnHeight(((center << extra) - root - 1) << unit, divisor << extra))
                {
                    return height;
                }
            }
        }

        private static BigInteger FloorSquareRoot(BigInteger value)
        {
            // Integer Newton iteration from above stops at the floor of the square root.
            var root = BigInteger.One << (int)((value.GetBitLength() + 1) / 2);
            while (true)
            {
                var next = (root + (value / root)) >> 1;
                if (next >= root)
                {
                    return root;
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
}
