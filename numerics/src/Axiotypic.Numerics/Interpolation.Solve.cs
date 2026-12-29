// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using static Axiotypic.Numerics.ExactDouble;

namespace Axiotypic.Numerics;

public sealed partial class Interpolation
{
    /// <summary>Finds every point within the samples where the curve has a value.</summary>
    /// <remarks>
    /// <para>Use this to read a curve backwards. A curve that always rises or always falls has at most one such point.
    /// Most results are single points, with equal start and end. Where the curve is flat at the value, the result is
    /// the whole flat part. On a step curve, it ends at the last double before the next step begins. A step that jumps
    /// over the value gives no result.</para>
    /// <para>A knot whose sample equals the value is found exactly. If a spline is also flat there, a crossing beside
    /// the knot that rounding can explain is left out. One can remain if the knots are very unevenly spaced, or beside a
    /// flat knot of an Akima curve. Between knots, if a turn of the curve only just reaches the value, rounding decides
    /// whether there are two results, one or none. The time is proportional to the number of knots.</para>
    /// </remarks>
    /// <param name="value">The value to look for. No point has a value that is NaN or infinite.</param>
    /// <returns>The points and flat parts in increasing order, without overlaps, or an empty array.</returns>
    public Range<double>[] Solve(double value)
    {
        if (!double.IsFinite(value))
        {
            return [];
        }

        var found = new List<Range<double>>();
        if (_isStep)
        {
            SolveStep(value, found);
            return [.. found];
        }

        for (var i = 0; i < _x.Length; i++)
        {
            var knot = _x[i] / _xScale;
            var isLast = i == _x.Length - 1;
            if (_y[i] / _yScale == value)
            {
                Add(found, knot, isLast || !IsFlat(i) ? knot : _x[i + 1] / _xScale);
            }

            if (isLast)
            {
                continue;
            }

            if (_coefficients is not null)
            {
                SolveCubic(i, value, found);
            }
            else if (IsBetween(value, _y[i], _y[i + 1]))
            {
                var point = Line(value, _y[i], _y[i + 1], knot, _x[i + 1]);
                Add(found, point, point);
            }
        }

        return [.. found];
    }

    private static bool IsBetween(double value, double left, double right) =>
        (left < value && value < right) || (right < value && value < left);

    private bool IsFlat(int interval) =>
        _y[interval] == _y[interval + 1]
            && (_coefficients is null || (_coefficients[interval] == 0 && _coefficients[interval + 1] == 0));

    // The next step has its own value at the knot where it begins, so stop at the last double before that knot.
    private void SolveStep(double value, List<Range<double>> found)
    {
        for (var i = 0; i < _x.Length; i++)
        {
            if (_y[i] != value)
            {
                continue;
            }

            var start = _x[i];
            while (i + 1 < _x.Length && _y[i + 1] == value)
            {
                i++;
            }

            found.Add(new(start, i + 1 < _x.Length ? Math.BitDecrement(_x[i + 1]) : _end));
        }
    }

    // Two crossings can round to the same point, and flat parts can meet at a knot.
    private static void Add(List<Range<double>> found, double start, double end)
    {
        if (found.Count == 0 || start > found[^1].End)
        {
            found.Add(new(start, end));
        }
        else if (end > found[^1].End)
        {
            found[^1] = new(found[^1].Start, end);
        }
    }

    // Find the crossings strictly between two knots. Work from the nearer knot to keep precision close to it.
    private void SolveCubic(int interval, double value, List<Range<double>> found)
    {
        var target = value * _yScale;
        var left = Cubic(interval, fromRight: false, target);
        var right = Cubic(interval, fromRight: true, target);
        // The curve stays within the range of its Bézier points.
        var control0 = left.C0 + left.C1 / 3;
        var control1 = right.C0 + right.C1 / 3;
        if (Math.Min(Math.Min(left.C0, control0), Math.Min(control1, right.C0)) > 0
            || Math.Max(Math.Max(left.C0, control0), Math.Max(control1, right.C0)) < 0)
        {
            return;
        }

        var fits = Math.Abs(left.C1) + Math.Abs(left.C2) + Math.Abs(left.C3) < 1e300;
        if (!fits || target / _yScale != value || IsTiny(left.C0) || IsTiny(right.C0))
        {
            // Scaling down can round the value, even to zero. The products below could overflow or lose digits. Each
            // could give a wrong sign.
            left = ExactCubic(interval, fromRight: false, value);
            right = ExactCubic(interval, fromRight: true, value);
        }

        Span<double> crossings = stackalloc double[3];
        var middle = left.Sign(0.5);
        var count = FindCrossings(left, Math.Sign((_y[interval] / _yScale).CompareTo(value)), middle, crossings);
        for (var i = 0; i < count; i++)
        {
            AddCrossing(left, crossings[i], fromRight: false);
        }

        if (middle == 0)
        {
            AddCrossing(left, 0.5, fromRight: false);
        }

        count = FindCrossings(right, Math.Sign((_y[interval + 1] / _yScale).CompareTo(value)), middle, crossings);
        for (var i = count - 1; i >= 0; i--)
        {
            AddCrossing(right, crossings[i], fromRight: true);
        }

        static bool IsTiny(double height) => height != 0 && Math.Abs(height) < 1e-290;

        void AddCrossing(in Polynomial cubic, double t, bool fromRight)
        {
            if (IsRounding(cubic, t, interval, fromRight))
            {
                return;
            }

            var point = ToPoint(cubic, t, interval, fromRight, value);
            Add(found, point, point);
        }
    }

    // Whether a crossing beside a knot that has the value comes only from rounding. A spline that is flat at the knot
    // can keep a tiny slope there, and then it crosses the value again. The crossing is real if the curve leaves the
    // value faster than that error in the slope would take it.
    private bool IsRounding(in Polynomial cubic, double t, int interval, bool fromRight)
    {
        var knot = fromRight ? interval + 1 : interval;
        // A caller chose the slopes that a spline stores for its ends. Exact coefficients are not in the units below.
        if (!_isSpline || cubic.C0 != 0 || cubic.Exact is not null
            || (_storesSlopes && (knot == 0 || knot == _x.Length - 1)))
        {
            return false;
        }

        // A stored slope comes from the interval on the right of its knot. If a slope is zero, no term that it was
        // calculated from exceeds |c2| + |c3|, and each has the rounding of a few operations. Allow 45 times the
        // rounding unit of 2^-52. All of these are heights, so the units of the axes do not matter. The slope can also
        // keep rounding from much wider intervals nearby. This leaves that out, because a larger limit could drop a real
        // crossing.
        var source = _storesSlopes ? knot : interval;
        var (_, _, c2, c3, _) = Cubic(source, fromRight: source != knot, _y[knot]);
        var width = (_x[interval + 1] - _x[interval]) / (_x[source + 1] - _x[source]);
        var error = 1e-14 * (Math.Abs(c2) + Math.Abs(c3)) * width;
        // The mean slope from the knot is a parabola that falls to zero at the crossing. Two more points limit it.
        t *= 0.5;
        return Math.Abs(cubic.C1) <= error && Math.Abs(cubic.C1 + t * (cubic.C2 + t * cubic.C3)) <= error;
    }

    // The curve less a value as a polynomial in the fraction of the interval, from zero at one knot to one at the other.
    // With exact coefficients, the others have the right ratios and serve only to find the turns.
    private readonly record struct Polynomial(double C0, double C1, double C2, double C3,
        ExactPolynomial? Exact = null)
    {
        public int Sign(double t) => Exact?.Sign(t) ?? Math.Sign(C0 + t * (C1 + t * (C2 + t * C3)));
    }

    private sealed record ExactPolynomial(BigInteger C0, BigInteger C1, BigInteger C2, BigInteger C3)
    {
        public int Sign(double t)
        {
            // The fraction is at most one half, so its exponent is negative. Clear the powers of two below.
            BigInteger significand = ExactProductSum.Significand(t, out var exponent);
            var sum = C3 * significand + (C2 << -exponent);
            sum = sum * significand + (C1 << (-2 * exponent));
            return (sum * significand + (C0 << (-3 * exponent))).Sign;
        }
    }

    private Polynomial Cubic(int interval, bool fromRight, double target)
    {
        var (i, j) = fromRight ? (interval + 1, interval) : (interval, interval + 1);
        var width = _x[j] - _x[i];
        var rise = _y[j] - _y[i];
        var a = width * _coefficients![i];
        var b = width * _coefficients[j];
        if (_storesSlopes)
        {
            return new(_y[i] - target, a, 3 * rise - 2 * a - b, a + b - 2 * rise);
        }

        a *= width;
        b *= width;
        return new(_y[i] - target, rise - 2 * a - b, 3 * a, b - a);
    }

    private Polynomial ExactCubic(int interval, bool fromRight, double value)
    {
        var (i, j) = fromRight ? (interval + 1, interval) : (interval, interval + 1);
        var (c0, c1, c2, c3, scale) = ExactCoefficients(_x[i], _x[j], _y[i], _y[j], _coefficients![i],
            _coefficients[j]);
        var shift = Math.ILogB(_yScale);
        var target = InSubnormalUnits(value) * scale;
        if (shift < 0)
        {
            (c0, c1, c2, c3) = (c0 << -shift, c1 << -shift, c2 << -shift, c3 << -shift);
        }
        else
        {
            target <<= shift;
        }

        c0 -= target;
        var bits = Math.Max(c1.GetBitLength(), Math.Max(c2.GetBitLength(), c3.GetBitLength()));
        var excess = (int)Math.Max(0, bits - 1000);
        return new((double)(c0 >> excess), (double)(c1 >> excess), (double)(c2 >> excess), (double)(c3 >> excess),
            new(c0, c1, c2, c3));
    }

    // Find where a cubic changes sign in the half of the interval beside its first knot, given its signs at both ends
    // of that half. Between two turns the curve only rises or only falls, so it crosses zero at most once.
    private int FindCrossings(in Polynomial cubic, int sign, int middleSign, Span<double> crossings)
    {
        // A PCHIP curve turns only at its knots, although its rounded slopes can suggest otherwise.
        var (first, second) = _preserveShape ? (0.5, 0.5) : Turns(cubic);
        var count = 0;
        double from = 0;
        foreach (var turn in (ReadOnlySpan<double>)[first, second, 0.5])
        {
            var isMiddle = turn == 0.5;
            var nextSign = isMiddle ? middleSign : cubic.Sign(turn);
            if (sign * nextSign < 0)
            {
                crossings[count++] = Bisect(cubic, from, turn, sign);
            }
            else if (nextSign == 0 && !isMiddle)
            {
                crossings[count++] = turn;
            }

            if (isMiddle)
            {
                break;
            }

            (from, sign) = (turn, nextSign);
        }

        return count;
    }

    // The fractions between zero and one half where the slope is zero, in increasing order. One half fills an empty
    // place.
    private static (double First, double Second) Turns(in Polynomial cubic)
    {
        // Solve c1 + 2 c2 t + 3 c3 t^2 = 0. Scale first so that no square overflows.
        var (a, b, c) = (3 * cubic.C3, cubic.C2, cubic.C1);
        var largest = Math.Max(Math.Abs(a), Math.Max(Math.Abs(b), Math.Abs(c)));
        var exponent = largest == 0 ? 0 : -Math.ILogB(largest);
        (a, b, c) = (Math.ScaleB(a, exponent), Math.ScaleB(b, exponent), Math.ScaleB(c, exponent));
        var discriminant = b * b - a * c;
        if (!(discriminant > 0))
        {
            return (0.5, 0.5);
        }

        // Add numbers of the same sign, so that neither root cancels.
        var sum = -(b + Math.CopySign(Math.Sqrt(discriminant), b));
        var first = Inside(sum / a);
        var second = Inside(c / sum);
        return first <= second ? (first, second) : (second, first);

        static double Inside(double t) => t > 0 && t < 0.5 ? t : 0.5;
    }

    // Halve the count of doubles between two fractions with opposite signs until they are neighbors. The second of them
    // then has an exact zero, if there is one.
    private static double Bisect(in Polynomial cubic, double from, double to, int sign)
    {
        var low = BitConverter.DoubleToInt64Bits(from);
        var high = BitConverter.DoubleToInt64Bits(to);
        while (high - low > 1)
        {
            var middle = low + (high - low) / 2;
            if (cubic.Sign(BitConverter.Int64BitsToDouble(middle)) == sign)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        return BitConverter.Int64BitsToDouble(high);
    }

    private double ToPoint(in Polynomial cubic, double t, int interval, bool fromRight, double value)
    {
        var x0 = _x[fromRight ? interval + 1 : interval];
        var x1 = _x[fromRight ? interval : interval + 1];
        var knot = x0 / _xScale;
        var isStraight = t * (Math.Abs(cubic.C2) + Math.Abs(cubic.C3)) < 1e-17 * Math.Abs(cubic.C1);
        if (!isStraight || double.IsNormal(t))
        {
            var width = x1 / _xScale - knot;
            return double.IsFinite(width) ? knot + t * width : (x0 + t * (x1 - x0)) / _xScale;
        }

        // The curve is straight up to a crossing this close to the knot, but its fraction can have lost digits.
        var exact = cubic.Exact ?? ExactCubic(interval, fromRight, value).Exact!;
        var start = InSubnormalUnits(knot);
        var span = InSubnormalUnits(x1 / _xScale) - start;
        return DivideInSubnormalUnits(start * exact.C1 - exact.C0 * span, exact.C1);
    }
}
