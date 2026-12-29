// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// Computes means, variances and covariances of counts when a rate or probability varies across groups. Also tests
/// whether Poisson counts vary more than expected.
/// </summary>
public static class CountMoments
{
    /// <summary>Returns the unconditional mean and variance of a Poisson count given the moments of its random rate.</summary>
    /// <remarks>
    /// The mean count equals the mean rate. Its variance is the mean rate plus the variance of the rate. The first
    /// term measures randomness at a fixed rate and the second measures variation between rates.
    /// For two conditionally independent counts sharing the same rate, their covariance is the rate variance.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The mean or variance of the rate is negative or nonfinite, or a
    /// zero mean is paired with a nonzero variance.</exception>
    public static (double Mean, double Variance) MixedPoisson(double rateMean, double rateVariance)
    {
        if (!double.IsFinite(rateMean) || rateMean < 0)
            throw new ArgumentOutOfRangeException(nameof(rateMean));
        if (!double.IsFinite(rateVariance) || rateVariance < 0 || (rateMean == 0 && rateVariance != 0))
            throw new ArgumentOutOfRangeException(nameof(rateVariance));

        return (rateMean, rateMean + rateVariance);
    }

    /// <summary>Returns the moments of a binomial count when the trials share a random success probability.</summary>
    /// <remarks>
    /// For n trials with a shared probability of mean p and variance v, the count has mean np and variance np(1 − p) +
    /// n(n − 1)v. The extra term arises because a high probability makes success more likely on every trial in the
    /// group.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The trial count is negative, the mean p is outside [0, 1], the
    /// variance is outside [0, p(1 − p)], or either moment is NaN.</exception>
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
    /// <remarks>
    /// First draw the category probabilities together from a Dirichlet distribution, then use them for every trial in
    /// a multinomial count. The concentrations set the relative frequencies. Increasing them in the same proportion
    /// reduces variation in the probabilities.
    /// The trial total is fixed. Each category has a positive finite concentration in input order.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The trial count is negative, the concentration vector is empty, a
    /// concentration is nonpositive or nonfinite, or a category index is out of range.</exception>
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
    /// <remarks>
    /// For a Poisson count, variance equals mean. An index well above one suggests extra variation. Compare counts
    /// over equal periods or areas so that differences in exposure do not inflate the index.
    /// Conditional on the observed total the expected counts are equal. The index is the sample variance
    /// divided by the sample mean. The test uses the upper chi-squared tail on one fewer degree of freedom than
    /// the number of observations. An all-zero sample gives an undefined index and statistic.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">There are fewer than two counts or a count is negative.</exception>
    public static (double Index, ChiSquaredTestResult Test) PoissonDispersion(ReadOnlySpan<int> counts)
    {
        var test = ChiSquaredTest.GoodnessOfFit<int>(counts);
        return (test.Statistic / test.DegreesOfFreedom, test);
    }
}
