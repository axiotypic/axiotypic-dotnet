// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A prior for a correlation matrix, such as the correlations between group deviations.</summary>
/// <remarks>
/// With two variables, a single correlation ρ describes how they vary together. With more variables the
/// pairwise correlations must form a valid matrix. This prior chooses the correlations jointly.
/// </remarks>
public sealed class CorrelationPrior
{
    private CorrelationPrior(double eta) => Eta = eta;

    /// <summary>Gets the shape η. The density of a matrix Ω is proportional to det(Ω) raised to η − 1.</summary>
    public double Eta { get; }

    /// <summary>Specifies the Lewandowski, Kurowicka and Joe (2009) distribution with positive shape.</summary>
    /// <remarks>
    /// At η = 1 the density is uniform over correlation matrices. In two dimensions this gives a uniform
    /// correlation from −1 to 1. Larger η favors matrices closer to the identity, with correlations closer to zero.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The shape is nonfinite or at most zero.</exception>
    public static CorrelationPrior Lkj(double eta)
    {
        if (!double.IsFinite(eta) || eta <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(eta));
        }

        return new CorrelationPrior(eta);
    }
}

// A single partial correlation c = tanh(t / 2). Work with log sech(t / 2) even when c rounds to ±1.
internal static class PartialCorrelation
{
    internal static double LogSechHalf(double t)
    {
        var x = 0.5 * Math.Abs(t);
        if (x < 1)
        {
            // cosh(x) = 1 + 2 sinh²(x / 2). Keep the quadratic term near independence.
            var s = Math.Sinh(0.5 * x);
            return -VectorFunctions.LogOnePlus(2 * s * s);
        }

        return (Math.Log(2) - x) - Math.Log(1 + Math.Exp(-2 * x));
    }

    // -log(2 B(1/2, alpha)). Recur once for small shapes and use the gamma ratio
    // asymptotic for large shapes. In between, sqrt(2a) f_{t(2a)}(0) = 1/B(1/2,a).
    internal static double LogNormalizer(double alpha)
    {
        if (alpha < 0.5)
        {
            return LogNormalizer(alpha + 1) + Math.Log(alpha) - Math.Log(alpha + 0.5);
        }

        if (alpha >= 1e8)
        {
            return (0.5 * (Math.Log(alpha) - Math.Log(Math.PI))) - Math.Log(2) - (0.125 / alpha);
        }

        var df = 2 * alpha;
        return Math.Log(0.5 * Math.Sqrt(df) * new StudentTDistribution(df).Density(0));
    }

    // Log density on |t| is concave. Its tangent at w bounds it from above and
    // gives an exponential proposal of rate alpha tanh(w/2). Reflect with equal probability.
    internal static double Sample(double alpha, IRandomSource rng)
    {
        var w = alpha < 1 ? 1 / alpha : Math.Sqrt(2 / alpha);
        var rate = alpha * Math.Tanh(0.5 * w);
        if (!double.IsFinite(w) || rate == 0)
        {
            throw new ArithmeticException("The LKJ shape requires logits outside the representable range.");
        }

        var peak = LogSechHalf(w);
        while (true)
        {
            var x = -Math.Log(1 - rng.NextDouble()) / rate;
            if (!double.IsFinite(x))
            {
                throw new ArithmeticException("The sampled partial-correlation logit overflowed.");
            }

            var logAcceptance = (2 * (alpha * (LogSechHalf(x) - peak))) + (rate * (x - w));
            if (Math.Log(1 - rng.NextDouble()) <= logAcceptance)
            {
                return rng.NextDouble() < 0.5 ? -x : x;
            }
        }
    }
}
