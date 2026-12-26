// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;

namespace Axiotypic.Numerics;

public sealed partial class Interpolation
{
    // Scale extreme axes by powers of two before differencing or forming slopes. Keep the
    // transformation reversible so that no two knots coalesce and exact queries round-trip.
    private static double ScaleSamples(Span<double> samples, double magnitude)
    {
        if (magnitude == 0 || Math.ILogB(magnitude) is >= -256 and <= 256)
        {
            return 1;
        }

        var factor = Math.ScaleB(1, Math.Min(1023, -Math.ILogB(magnitude)));
        for (var i = 0; i < samples.Length; i++)
        {
            var original = samples[i];
            samples[i] *= factor;
            if (samples[i] / factor != original)
            {
                throw new ArithmeticException("The range of sample magnitudes is too wide for cubic interpolation.");
            }
        }

        return factor;
    }

    // Slopes in the units of the scaled axes.
    private void ScaleSlopes(ReadOnlySpan<double> slopes, Span<double> scaled)
    {
        var exponent = Math.ILogB(_yScale) - Math.ILogB(_xScale);
        for (var i = 0; i < slopes.Length; i++)
        {
            scaled[i] = Math.ScaleB(slopes[i], exponent);
            if (Math.ScaleB(scaled[i], -exponent) != slopes[i])
            {
                throw new ArithmeticException("The range of slope magnitudes is too wide for cubic interpolation.");
            }
        }
    }

    // A slope from the caller, or from a much narrower interval beside this one, can take the curve out of range
    // between two knots. A coefficient that is not finite always does.
    private bool CanOverflowBetweenKnots()
    {
        const double Limit = 1e300;
        // Most fits stay far below the limit even if the largest coefficient applied across all the samples.
        var range = _x[^1] - _x[0];
        if ((_storesSlopes ? range : range * range) * VectorKernels.MaxAbs(_coefficients) < Limit)
        {
            return false;
        }

        for (var i = 1; i < _x.Length; i++)
        {
            var width = _x[i] - _x[i - 1];
            var factor = _storesSlopes ? width : width * width;
            if (!(factor * Math.Abs(_coefficients![i - 1]) < Limit && factor * Math.Abs(_coefficients[i]) < Limit))
            {
                return true;
            }
        }

        return false;
    }

    // The slope at a knot is a weighted mean of the secants beside it. Each weight is the change between the two
    // secants on the other side, so the curve follows the side that is closer to a line.
    // H. Akima (1970), https://doi.org/10.1145/321607.321609
    private static void FitAkima(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> slopes)
    {
        // Two more secants beyond each end continue the change between the last two there.
        var c = (y[1] - y[0]) / (x[1] - x[0]);
        var d = (y[2] - y[1]) / (x[2] - x[1]);
        var b = 2 * c - d;
        var a = 2 * b - c;
        for (var i = 0; i < x.Length; i++)
        {
            var left = Math.Abs(b - a);
            var right = Math.Abs(d - c);
            // Lines on both sides leave the weights to rounding. Then the slope is the plain mean, as Akima chose.
            // SciPy has the same limit but compares with the largest change of all, so a distant sample can alter the
            // curve.
            var known = left + right > 1e-9 * (Math.Abs(a) + Math.Abs(b) + Math.Abs(c) + Math.Abs(d));
            slopes[i] = known ? b + left / (left + right) * (c - b) : 0.5 * b + 0.5 * c;
            (a, b, c) = (b, c, d);
            d = i + 3 < x.Length ? (y[i + 3] - y[i + 2]) / (x[i + 3] - x[i + 2]) : 2 * c - b;
        }
    }

    private static void FitPchip(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> slopes)
    {
        var h = x[1] - x[0];
        var secant = (y[1] - y[0]) / h;
        for (var i = 1; i < x.Length - 1; i++)
        {
            var nextH = x[i + 1] - x[i];
            var nextSecant = (y[i + 1] - y[i]) / nextH;
            var left = h / (h + nextH);
            var right = nextH / (h + nextH);
            if (i == 1)
            {
                slopes[0] = EndSlope(secant, nextSecant, left);
            }

            if (i == x.Length - 2)
            {
                slopes[^1] = EndSlope(nextSecant, secant, right);
            }

            // At a turn or a flat segment the derivative is zero. Otherwise use the
            // Fritsch-Butland weighted harmonic mean, dividing the smaller magnitude by
            // the larger to avoid overflowing a reciprocal or a product of two secants.
            if (secant != 0 && nextSecant != 0 && Math.Sign(secant) == Math.Sign(nextSecant))
            {
                var w1 = (1 + right) / 3;
                var w2 = (1 + left) / 3;
                slopes[i] = Math.Abs(secant) <= Math.Abs(nextSecant)
                    ? secant / (w1 + w2 * (secant / nextSecant))
                    : nextSecant / (w2 + w1 * (nextSecant / secant));
            }

            h = nextH;
            secant = nextSecant;
        }

        static double EndSlope(double first, double second, double weight)
        {
            // Opposing finite secants can overflow when subtracted even
            // though the weighted correction and the slope both fit.
            var difference = first - second;
            var slope = double.IsFinite(difference)
                ? first + weight * difference
                : (1 + weight) * first - weight * second;
            if (Math.Sign(slope) != Math.Sign(first))
            {
                return 0;
            }

            return Math.Sign(first) != Math.Sign(second) && Math.Abs(slope) > 3 * Math.Abs(first)
                ? 3 * first : slope;
        }
    }

    // Write the second derivative divided by six at each knot. Solving for curvature
    // uses differences of secants, so equal secants give an exactly flat curvature
    // even when adjacent intervals differ greatly in width. Slopes at the ends replace the boundary condition.
    private static void FitSpline(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> curvature,
        SplineBoundaryCondition boundary, ReadOnlySpan<double> endSlopes)
    {
        var notAKnot = boundary == SplineBoundaryCondition.NotAKnot && endSlopes.IsEmpty;
        if (x.Length <= 4 && notAKnot)
        {
            // A single quadratic or cubic. Use Newton divided differences directly,
            // avoiding a singular system when the two central knots almost coincide.
            var first = (y[1] - y[0]) / (x[1] - x[0]);
            var second = (y[2] - y[1]) / (x[2] - x[1]);
            var a = (second - first) / (x[2] - x[0]);
            if (x.Length == 3)
            {
                curvature.Fill(a / 3);
                return;
            }

            var third = (y[3] - y[2]) / (x[3] - x[2]);
            var b = (third - second) / (x[3] - x[1]);
            var c = (b - a) / (x[3] - x[0]);
            for (var i = 0; i < x.Length; i++)
            {
                curvature[i] = (a + c * ((x[i] - x[0]) + (x[i] - x[1]) + (x[i] - x[2]))) / 3;
            }

            return;
        }

        var upper = ArrayPool<double>.Shared.Rent(x.Length);
        try
        {
            // Match first derivatives. Divide each row by the sum of its two interval
            // widths and use tridiagonal elimination on the interior knots. For natural
            // splines the array's initial zeros already impose the endpoint conditions.
            var h = x[1] - x[0];
            var first = (y[1] - y[0]) / h;
            upper[0] = 0;
            if (!endSlopes.IsEmpty)
            {
                upper[0] = 0.5;
                curvature[0] = 0.5 * ((first - endSlopes[0]) / h);
            }

            for (var i = 1; i < x.Length - 1; i++)
            {
                var nextH = x[i + 1] - x[i];
                var second = (y[i + 1] - y[i]) / nextH;
                var lower = h / (h + nextH);
                var above = nextH / (h + nextH);
                var diagonal = 2.0;
                var rhs = (second - first) / (h + nextH);

                // Not-a-knot matches third derivatives across the first two and last
                // two intervals. Eliminate the endpoint using that linear relation.
                if (notAKnot)
                {
                    if (i == 1)
                    {
                        diagonal = 1 + above;
                        rhs *= above;
                        above -= lower;
                    }
                    else if (i == x.Length - 2)
                    {
                        diagonal = 1 + lower;
                        rhs *= lower;
                        lower -= above;
                    }
                }

                diagonal -= lower * upper[i - 1];
                rhs -= lower * curvature[i - 1];
                upper[i] = above / diagonal;
                curvature[i] = rhs / diagonal;
                h = nextH;
                first = second;
            }

            if (!endSlopes.IsEmpty)
            {
                curvature[^1] = ((endSlopes[1] - first) / h - curvature[^2]) / (2 - upper[x.Length - 2]);
            }

            for (var i = x.Length - 2; i >= 0; i--)
            {
                curvature[i] -= upper[i] * curvature[i + 1];
            }

            if (notAKnot)
            {
                curvature[0] = Endpoint(x, y, curvature, 0, 1);
                curvature[^1] = Endpoint(x, y, curvature, x.Length - 1, -1);
            }
            else if (boundary == SplineBoundaryCondition.Periodic)
            {
                JoinEnds(x, y, curvature, upper);
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(upper);
        }
    }

    // Turn a natural spline into a periodic one. Add a multiple of the spline that passes through zeros and has a unit
    // coefficient at both ends, so that the slopes at the ends agree.
    private static void JoinEnds(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> curvature,
        ReadOnlySpan<double> upper)
    {
        var n = x.Length;
        var unit = ArrayPool<double>.Shared.Rent(n);
        try
        {
            // The rows are those of the natural spline, so its elimination still holds.
            unit[0] = 1;
            for (var i = 1; i < n - 1; i++)
            {
                var lower = (x[i] - x[i - 1]) / (x[i + 1] - x[i - 1]);
                unit[i] = -lower * unit[i - 1] / (2 - lower * upper[i - 1]);
            }

            unit[n - 1] = 1;
            for (var i = n - 2; i > 0; i--)
            {
                unit[i] -= upper[i] * unit[i + 1];
            }

            var h = x[1] - x[0];
            var last = x[^1] - x[^2];
            var right = h / (last + h);
            var left = last / (last + h);
            var rhs = ((y[1] - y[0]) / h - (y[^1] - y[^2]) / last) / (last + h);
            var end = (rhs - right * curvature[1] - left * curvature[^2])
                / (2 + right * unit[1] + left * unit[n - 2]);
            for (var i = 0; i < n; i++)
            {
                curvature[i] += end * unit[i];
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(unit);
        }
    }

    private static double Endpoint(ReadOnlySpan<double> x, ReadOnlySpan<double> y, ReadOnlySpan<double> curvature,
        int i, int step)
    {
        var j = i + step;
        var k = j + step;
        var h = x[j] - x[i];
        var nextH = x[k] - x[j];
        if (Math.Abs(h) <= Math.Abs(nextH))
        {
            return curvature[j] + (h / nextH) * (curvature[j] - curvature[k]);
        }

        // Use the original interior equation to avoid magnifying rounding error
        // by a large width ratio.
        var difference = (y[k] - y[j]) / nextH - (y[j] - y[i]) / h;
        return (difference - 2 * (h + nextH) * curvature[j] - nextH * curvature[k]) / h;
    }
}
