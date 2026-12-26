// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Integration;

public static partial class Integrate
{
    /// <summary>Integrates a function on a finite interval with exactly <paramref name="order"/> Gauss–Legendre nodes.</summary>
    /// <remarks>Orders 1 through 256 are supported. Equal bounds skip evaluation. A non-finite sample returns NaN.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is not finite, or <paramref name="order"/> is outside
    /// 1 through 256.</exception>
    public static double GaussLegendre(Func<double, double> function, double lowerBound, double upperBound, int order = 16)
    {
        ValidateFinite(function, lowerBound, upperBound);
        var evaluations = 0;
        return Gaussian(function, lowerBound, upperBound, GaussLegendreRule.Create(order), ref evaluations);
    }

    /// <summary>Integrates with Gauss–Legendre orders n and floor(n/2), using the absolute difference to estimate error.</summary>
    /// <remarks>The higher order must be between 2 and 256. The two rules do not generally share nodes.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is not finite, or <paramref name="order"/> is outside
    /// 2 through 256.</exception>
    public static QuadratureEstimate EstimateGaussLegendre(Func<double, double> function, double lowerBound,
        double upperBound, int order = 16)
    {
        ValidateFinite(function, lowerBound, upperBound);
        ArgumentOutOfRangeException.ThrowIfLessThan(order, 2);
        var evaluations = 0;
        var fine = Gaussian(function, lowerBound, upperBound, GaussLegendreRule.Create(order), ref evaluations);
        if (!double.IsFinite(fine))
        {
            return new(double.NaN, double.NaN, evaluations);
        }

        var coarse = Gaussian(function, lowerBound, upperBound, GaussLegendreRule.Create(order / 2), ref evaluations);
        return Estimate(fine, Math.Abs(fine - coarse), evaluations);
    }

    /// <summary>Composite trapezoidal integration on a finite interval with an error estimate from nested grids.</summary>
    /// <remarks>Use a positive even number of intervals. The estimate is one third of the absolute change on halving the spacing.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is not finite, or <paramref name="intervals"/> is not a
    /// positive even number.</exception>
    public static QuadratureEstimate Trapezoid(Func<double, double> function, double lowerBound, double upperBound,
        int intervals = 64)
    {
        ValidateFinite(function, lowerBound, upperBound);
        return Composite(function, lowerBound, upperBound, intervals, simpson: false);
    }

    /// <summary>Composite Simpson integration on a finite interval with an error estimate from nested grids.</summary>
    /// <remarks>Use a positive multiple of four intervals. The estimate is one fifteenth of the absolute change on halving the spacing.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is not finite, or <paramref name="intervals"/> is not a
    /// positive multiple of four.</exception>
    public static QuadratureEstimate Simpson(Func<double, double> function, double lowerBound, double upperBound,
        int intervals = 64)
    {
        ValidateFinite(function, lowerBound, upperBound);
        return Composite(function, lowerBound, upperBound, intervals, simpson: true);
    }

    private static void ValidateFinite(Func<double, double> function, double lowerBound, double upperBound)
    {
        ArgumentNullException.ThrowIfNull(function);
        if (!double.IsFinite(lowerBound))
        {
            throw new ArgumentOutOfRangeException(nameof(lowerBound));
        }

        if (!double.IsFinite(upperBound))
        {
            throw new ArgumentOutOfRangeException(nameof(upperBound));
        }
    }

    private static double Gaussian(Func<double, double> function, double a, double b, GaussLegendreRule rule,
        ref int evaluations)
    {
        if (a == b)
        {
            return 0;
        }

        var mid = Midpoint(a, b);
        var half = HalfWidth(a, b);
        var lower = Math.Min(a, b);
        var upper = Math.Max(a, b);
        var nodes = rule.Nodes;
        var weights = rule.Weights;
        Span<double> samples = stackalloc double[nodes.Length];
        var magnitude = 0.0;
        for (var i = 0; i < nodes.Length; i++)
        {
            // On a very narrow interval the rounded midpoint can be an endpoint.
            var x = Math.FusedMultiplyAdd(half, nodes[i], mid);
            var sample = function(Math.Clamp(x, lower, upper));
            evaluations++;
            if (!double.IsFinite(sample))
            {
                return double.NaN;
            }

            samples[i] = sample;
            magnitude = Math.Max(magnitude, Math.Abs(sample));
        }

        var exponent = NormalizationExponent(magnitude);
        if (exponent != 0)
        {
            ScaleSamples(samples, exponent);
        }

        var sum = NewSum();
        for (var i = 0; i < samples.Length; i++)
        {
            sum.Add(samples[i] * weights[i]);
        }

        return ScaleByHalfWidth(a, b, sum.GetSum(), exponent);
    }

    private static QuadratureEstimate Composite(Func<double, double> function, double a, double b,
        int intervals, bool simpson)
    {
        if (intervals <= 0 || intervals % (simpson ? 4 : 2) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(intervals), simpson
                ? "Use a positive multiple of four intervals." : "Use a positive even number of intervals.");
        }

        if (a == b)
        {
            return new(0, 0, 0);
        }

        var fine = NewSum();
        var coarse = NewSum();
        var width = b - a;
        var scale = 0;
        ClearUpperVectorState(width);
        for (var i = 0; i <= intervals; i++)
        {
            var t = (double)i / intervals;
            var x = i == 0 ? a : i == intervals ? b : double.IsFinite(width)
                ? Math.FusedMultiplyAdd(t, width, a) : (1 - t) * a + t * b;
            var y = function(x);
            if (!double.IsFinite(y))
            {
                return new(double.NaN, double.NaN, i + 1);
            }

            // Accumulate integer weights and divide only once. Large integrands
            // need headroom for the weights and up to int.MaxValue samples.
            if (scale == 0 && Math.Abs(y) > 1e290)
            {
                scale = 64;
                var fineValue = fine.GetSum();
                var coarseValue = coarse.GetSum();
                fine = NewSum();
                coarse = NewSum();
                fine.Add(Math.ScaleB(fineValue, -scale));
                coarse.Add(Math.ScaleB(coarseValue, -scale));
            }

            if (scale != 0)
            {
                y = Math.ScaleB(y, -scale);
            }

            // Every other fine-grid sample belongs to the coarse grid.
            var endpoint = i == 0 || i == intervals;
            fine.Add(y * Weight(i, endpoint, simpson));
            if ((i & 1) == 0)
            {
                coarse.Add(y * Weight(i / 2, endpoint, simpson));
            }
        }

        var denominator = intervals * (simpson ? 3.0 : 2.0);
        var value = Finish(fine.GetSum());
        var change = Finish(fine.GetSum() - 2 * coarse.GetSum());
        return Estimate(value, Math.Abs(change) / (simpson ? 15 : 3), intervals + 1);

        static int Weight(int i, bool endpoint, bool simpson) => endpoint ? 1 : simpson && (i & 1) != 0 ? 4 : 2;

        double Finish(double sum)
        {
            var exponent = scale;
            if (sum != 0 && Math.Abs(sum) < 1e-290)
            {
                var adjustment = Math.ILogB(sum);
                sum = Math.ScaleB(sum, -adjustment);
                exponent += adjustment;
            }

            return double.IsFinite(width) ? RescaleProduct(width, sum / denominator, exponent)
                : RescaleProduct(HalfWidth(a, b), sum / denominator, exponent + 1);
        }
    }

    private static QuadratureEstimate Estimate(double value, double error, int evaluations) =>
        double.IsFinite(value) && double.IsFinite(error) ? new(value, error, evaluations)
            : new(double.NaN, double.NaN, evaluations);

    private static double Area(double a, double b, double mean) =>
        double.IsFinite(b - a) ? (b - a) * mean : HalfWidth(a, b) * mean * 2;
}
