// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One term and its two input derivatives per continuous report.</summary>
internal sealed class RangeLikelihood(RealDistribution law, Interval[] rows, bool mean)
{
    internal static Interval SupportOf(RealDistribution distribution, string parameter) => distribution switch
    {
        Normal => new(double.NegativeInfinity, double.PositiveInfinity),
        HalfNormal or LogNormal or Exponential or Weibull => new(0, double.PositiveInfinity),
        Uniform uniform => uniform.Bounds,
        _ => throw new ArgumentException($"{distribution.Name} does not support ranges.", parameter),
    };

    internal static Expr Terms(RealDistribution distribution, ValueRange[] observed, string parameter)
    {
        var truncated = distribution as Truncated;
        var original = truncated?.Original ?? distribution;
        var support = SupportOf(original, parameter);
        var limits = new Interval[observed.Length];
        for (var i = 0; i < observed.Length; i++)
        {
            var bounds = truncated?.Limit(i) ?? support;
            var row = observed[i];
            var lower = Math.Max(bounds.Lower, row.Lower);
            var upper = Math.Min(bounds.Upper, row.Upper);
            if (row.Lower == row.Upper ? !distribution.ContainsAt(row.Lower, i) : lower >= upper)
            {
                throw new ArgumentException($"The report at index {i} is impossible for {distribution.Name}.", nameof(observed));
            }

            limits[i] = new Interval(lower, upper);
        }

        return truncated is null ? Create(original, limits) : truncated.ReportTerms(limits);
    }

    internal static Expr Create(RealDistribution distribution, Interval[] limits, bool mean = false)
    {
        if (distribution is Uniform uniform)
        {
            if (mean)
            {
                return Expr.Constant(Array.ConvertAll(limits, row => row.FromCoordinate(0)));
            }

            return Expr.Constant(Array.ConvertAll(limits, row =>
                (row.Lower == row.Upper ? 0 : row.LogWidth) - uniform.Bounds.LogWidth));
        }

        var inputs = distribution.Inputs;
        return new Expr(Operation.ValueRange, limits.Length, inputs[0], inputs.Length == 1 ? null : inputs[1])
        {
            Ranges = new RangeLikelihood(distribution, limits, mean),
        };
    }

    internal RangeLikelihood SelectRows(int[] elements) => new(law, SelectedRows.Take(rows, elements), mean);

    /// <summary>Gets whether a range holds every possible value, so that its probability is 1 for all inputs.</summary>
    internal bool IsCertain(int row) => rows[row] == SupportOf(law, nameof(law));

    /// <summary>Gets whether a row has the same limits here and in the other term. One range can serve every row.</summary>
    internal bool HasSameLimits(RangeLikelihood other, int row) => LimitsOf(row) == other.LimitsOf(row);

    private Interval LimitsOf(int row) => rows[rows.Length == 1 ? 0 : row];

    internal void Evaluate(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> output,
        ReadOnlySpan<double> upstream = default, Span<double> dx = default, Span<double> dy = default)
    {
        for (var i = 0; i < rows.Length; i++)
        {
            var j = x.Length == 1 ? 0 : i;
            var k = y.Length == 1 ? 0 : i;
            var row = rows[i];
            if (mean)
            {
                output[i] = ConditionalMean(row, x[j], y.IsEmpty ? x[j] : y[k]);
                continue;
            }

            var (value, first, second) = law switch
            {
                Weibull => Weibull.Report(row, x[j], y[k]),
                Exponential => WaitingTime(row, x[j]),
                HalfNormal => Gaussian(row, 0, x[j], half: true),
                _ => Gaussian(row, x[j], y[k], logarithmic: law is LogNormal),
            };

            if (!output.IsEmpty)
            {
                output[i] = value;
                continue;
            }

            if (!dx.IsEmpty)
            {
                dx[j] += upstream[i] * first;
            }

            if (!dy.IsEmpty)
            {
                dy[k] += upstream[i] * second;
            }
        }
    }

    // Prediction only. Multiplying a lognormal density by the observation shifts the log mean by scale².
    private double ConditionalMean(Interval row, double first, double scale)
    {
        var (a, b) = row;
        if (law is Exponential)
        {
            var width = b - a;
            var t = width * first;
            if (t < 1e-4)
            {
                return a + (width * (0.5 - (t / 12)));
            }

            return a + ((1 / first) - (double.IsInfinity(t) ? 0 : width / BinomialKernels.ExpMinusOne(t)));
        }

        var location = law is HalfNormal ? 0 : first;
        var lower = law is LogNormal ? Math.Log(a) : a;
        var upper = law is LogNormal ? Math.Log(b) : b;
        var left = (lower - location) / scale;
        var right = (upper - location) / scale;
        var widthInScales = (law is LogNormal ? WidthOnLogScale(a, b, upper - lower) : upper - lower) / scale;
        var mass = NormalMass(left, right, widthInScales);
        if (law is LogNormal)
        {
            var shifted = NormalMass(left - scale, right - scale, widthInScales);
            return Math.Clamp(Math.Exp(location + (0.5 * scale * scale) + (shifted.Log - mass.Log)), a, b);
        }

        return Math.Clamp(Math.FusedMultiplyAdd(scale, mass.Location, location), a, b);
    }

    private static (double, double, double) WaitingTime(Interval row, double rate)
    {
        if (!(rate > 0))
        {
            return (double.NaN, 0, 0);
        }

        var (a, b) = row;
        if (a == b)
        {
            return (Math.Log(rate) - (rate * a), (1 / rate) - a, 0);
        }

        // S(a) - S(b) = S(a) (1 - exp(-rate (b-a))). The product can round to zero before taking its log.
        var width = b - a;
        var t = rate * width;
        var log = t == 0 ? Math.Log(rate) + Math.Log(width) : BinomialKernels.LogOneMinusExp(-t);
        var slope = t == 0 ? 1 / rate : double.IsInfinity(t) ? 0 : width / BinomialKernels.ExpMinusOne(t);
        return (log - (rate * a), slope - a, 0);
    }

    // Two close positive limits can have the same rounded logarithm.
    private static double WidthOnLogScale(double a, double b, double difference) => a > 0 && b - a < a
        ? VectorFunctions.LogOnePlus((b - a) / a) : difference;

    private static (double, double, double) Gaussian(Interval row, double mean, double scale,
        bool half = false, bool logarithmic = false)
    {
        if (!(scale > 0))
        {
            return (double.NaN, 0, 0);
        }

        var (a, b) = row;
        var lower = logarithmic ? Math.Log(a) : a;
        var z = (lower - mean) / scale;
        double log, location, spread;
        if (a == b)
        {
            log = (-0.5 * z * z) - NormalDensityKernels.HalfLogTwoPi - Math.Log(scale) - (logarithmic ? lower : 0);
            location = z;
            spread = (z * z) - 1;
        }
        else
        {
            var upper = logarithmic ? Math.Log(b) : b;
            var width = logarithmic ? WidthOnLogScale(a, b, upper - lower) : upper - lower;
            var standardized = width / scale;
            if (standardized < 1e-300 && double.IsFinite(z))
            {
                // Even adjacent doubles can mark a positive interval. Dividing its width by scale
                // can round to zero. Over such a short interval the density is constant to working precision.
                log = Math.Log(width) - Math.Log(scale) - (0.5 * z * z) - NormalDensityKernels.HalfLogTwoPi;
                location = z;
                spread = (z * z) - 1;
            }
            else
            {
                (log, location, spread) = NormalMass(z, (upper - mean) / scale, standardized);
            }
        }

        // If E[Z² − 1] overflows, the conditional variance (at most one) and the subtraction
        // of one are below rounding precision. Divide one factor of E[Z]² before multiplying.
        var scaleSlope = double.IsPositiveInfinity(spread) ? location / scale * location : spread / scale;
        return half ? (log + Math.Log(2), scaleSlope, 0) : (log, location / scale, scaleSlope);
    }

    // For Z in [a,b], the scores in units of 1/scale are E[Z] and E[Z²-1]. Integration by parts
    // gives both from the endpoint densities divided by the probability of the interval.
    private static (double Log, double Location, double Spread) NormalMass(double a, double b, double width)
    {
        if (double.IsNegativeInfinity(a))
        {
            if (double.IsPositiveInfinity(b))
            {
                return (0, 0, 0);
            }

            var slope = NormalKernels.WeightedLogSlope(b, 1);
            return (NormalKernels.LogProbability(b), -slope, -b * slope);
        }

        if (double.IsPositiveInfinity(b))
        {
            var slope = NormalKernels.WeightedLogSlope(-a, 1);
            return (NormalKernels.LogProbability(-a), slope, a * slope);
        }

        if (width * (1 + Math.Abs(a)) < 0.05)
        {
            return NarrowNormal(a + (0.5 * width), width);
        }

        if (a >= 0 || b <= 0)
        {
            // Reflect the left tail. Factor exp(−near²/2) out of both tails and both endpoint densities.
            // Subtracting logs of order near² to recover the slopes can lose every significant digit.
            var (near, far) = a >= 0 ? (a, b) : (-b, -a);
            var ratio = Math.Exp(-width * (near + (0.5 * width)));
            var mass = NormalFunctions.ScaledTail(near) - (ratio * NormalFunctions.ScaledTail(far));
            var denominator = NormalFunctions.SqrtTwoPi * mass;
            var location = (1 - ratio) / denominator;
            return (Math.Log(mass) - (0.5 * near * near), a >= 0 ? location : -location,
                (near - (far * ratio)) / denominator);
        }

        var high = NormalKernels.LogProbability(b);
        var low = NormalKernels.LogProbability(a);
        var log = high + BinomialKernels.LogOneMinusExp(low - high);
        var left = Math.Exp((-0.5 * a * a) - log - NormalDensityKernels.HalfLogTwoPi);
        var right = Math.Exp((-0.5 * b * b) - log - NormalDensityKernels.HalfLogTwoPi);
        return (log, left - right, (a * left) - (b * right));
    }

    // Four-point Gauss-Legendre integration on [-1,1]. The nodes are the roots of 35x⁴ - 30x² + 3.
    // Factoring out the midpoint density keeps the weights near one even 40 standard deviations out.
    private static (double, double, double) NarrowNormal(double center, double width)
    {
        ReadOnlySpan<double> nodes = [-0.8611363115940526, -0.3399810435848563, 0.3399810435848563, 0.8611363115940526];
        double mass = 0, first = 0, second = 0;
        for (var i = 0; i < nodes.Length; i++)
        {
            var offset = 0.5 * width * nodes[i];
            var z = center + offset;
            var weight = i is 0 or 3 ? 0.17392742256872693 : 0.32607257743127307;
            var scaled = weight * Math.Exp(-offset * (center + (0.5 * offset)));
            mass += scaled;
            first += scaled * z;
            second += scaled * ((z * z) - 1);
        }

        var log = Math.Log(width) + Math.Log(mass) - (0.5 * center * center) - NormalDensityKernels.HalfLogTwoPi;
        return (log, first / mass, second / mass);
    }
}
