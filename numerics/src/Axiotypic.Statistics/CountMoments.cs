// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>Moments of count mixtures and the equal-rate Poisson dispersion check.</summary>
public static class CountMoments
{
    /// <summary>Returns the unconditional mean and variance of a Poisson count given the moments of its random rate.</summary>
    /// <remarks>For two conditionally independent counts sharing the same rate, their covariance is the rate variance.</remarks>
    public static (double Mean, double Variance) MixedPoisson(double rateMean, double rateVariance)
    {
        if (!double.IsFinite(rateMean) || rateMean < 0)
            throw new ArgumentOutOfRangeException(nameof(rateMean));
        if (!double.IsFinite(rateVariance) || rateVariance < 0 || (rateMean == 0 && rateVariance != 0))
            throw new ArgumentOutOfRangeException(nameof(rateVariance));

        return (rateMean, rateMean + rateVariance);
    }

    /// <summary>Returns the moments of a binomial count when the trials share a random success probability.</summary>
    /// <remarks>The variance of the probability must lie between zero and its mean times one minus its mean.</remarks>
    public static (double Mean, double Variance) MixedBinomial(int trials, double probabilityMean,
        double probabilityVariance)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(trials);
        if (probabilityMean is not (>= 0 and <= 1))
            throw new ArgumentOutOfRangeException(nameof(probabilityMean));
        var variance = probabilityMean * (1 - probabilityMean);
        if (!(probabilityVariance >= 0 && probabilityVariance <= variance))
            throw new ArgumentOutOfRangeException(nameof(probabilityVariance));

        // Condition on the shared probability. Only distinct trials contribute the extra covariance.
        return (trials * probabilityMean, trials * (variance + (trials - 1) * probabilityVariance));
    }

    /// <summary>Gets the covariance of two counts under Dirichlet mixing, or the variance for equal indices.</summary>
    /// <remarks>The trial total is fixed. Each category has a positive finite concentration in input order.</remarks>
    public static double DirichletMultinomialCovariance(int trials, ReadOnlySpan<double> concentrations,
        int first, int second)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(trials);
        ArgumentOutOfRangeException.ThrowIfZero(concentrations.Length, nameof(concentrations));
        ArgumentOutOfRangeException.ThrowIfNegative(first);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(first, concentrations.Length);
        ArgumentOutOfRangeException.ThrowIfNegative(second);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(second, concentrations.Length);

        if (first > second)
            (first, second) = (second, first);

        var largest = 0.0;
        foreach (var value in concentrations)
        {
            if (!(value > 0 && double.IsFinite(value)))
                throw new ArgumentOutOfRangeException(nameof(concentrations));
            largest = Math.Max(largest, value);
        }

        // Scaling avoids overflow in the concentration sum. Add the other components directly
        // rather than subtracting a nearly unit probability to obtain the marginal variance.
        var rest = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        for (var i = 0; i < concentrations.Length; i++)
        {
            if (i != first)
                rest.Add(concentrations[i] / largest);
        }

        var other = rest.GetSum();
        rest.Add(concentrations[first] / largest);
        var sum = rest.GetSum();
        var p = concentrations[first] / largest / sum;
        var q = first == second ? other / sum : -concentrations[second] / largest / sum;
        var inflation = 1 + (trials - 1) / (1 + largest * sum);
        return trials * inflation * p * q;
    }

    /// <summary>Tests for overdispersion among independent Poisson counts of equal exposure and common rate.</summary>
    /// <remarks>Conditional on the observed total the expected counts are equal. The index is the sample variance
    /// divided by the sample mean. The test uses the upper chi-squared tail on one fewer degree of freedom than
    /// the number of observations. An all-zero sample gives an undefined index and statistic.</remarks>
    public static (double Index, ChiSquaredTestResult Test) PoissonDispersion(ReadOnlySpan<int> counts)
    {
        var test = ChiSquaredTest.GoodnessOfFit<int>(counts);
        return (test.Statistic / test.DegreesOfFreedom, test);
    }
}
