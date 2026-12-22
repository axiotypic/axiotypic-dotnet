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
    // even when adjacent intervals differ greatly in width.
    private static void FitSpline(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> curvature,
        SplineBoundaryCondition boundary)
    {
        if (x.Length <= 4 && boundary == SplineBoundaryCondition.NotAKnot)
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
                if (boundary == SplineBoundaryCondition.NotAKnot)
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

                if (i > 1)
                {
                    diagonal -= lower * upper[i - 1];
                    rhs -= lower * curvature[i - 1];
                }

                upper[i] = above / diagonal;
                curvature[i] = rhs / diagonal;
                h = nextH;
                first = second;
            }

            for (var i = x.Length - 3; i > 0; i--)
            {
                curvature[i] -= upper[i] * curvature[i + 1];
            }

            if (boundary == SplineBoundaryCondition.NotAKnot)
            {
                curvature[0] = Endpoint(x, y, curvature, 0, 1);
                curvature[^1] = Endpoint(x, y, curvature, x.Length - 1, -1);
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(upper);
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
