// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>The average effect of several studies from <see cref="PooledEstimate"/>, and how much the studies differ.</summary>
public readonly record struct PooledEstimateResult
{
    /// <summary>Gets the estimated average of the true effects of the studies.</summary>
    public required double Estimate { get; init; }

    /// <summary>
    /// Gets the standard error of <see cref="Estimate"/>. It treats <see cref="BetweenStudyStandardDeviation"/> as known.
    /// </summary>
    public required double StandardError { get; init; }

    /// <summary>
    /// Gets Cochran's Q: the sum of the squared distances of the estimates from their average, each in standard errors of
    /// its study. This average weights each study by one over its squared standard error.
    /// </summary>
    /// <remarks>
    /// If all studies had the same true effect, Q would be about the number of studies less one. A larger value suggests
    /// that they differ. With few studies, a value near that number says little, because Q then varies widely by chance.
    /// </remarks>
    public required double Q { get; init; }

    /// <summary>
    /// Gets I², the estimated share of the variation between the estimates that chance within the studies does not
    /// explain, from 0 to 1. Other software often gives it as a percentage.
    /// </summary>
    /// <remarks>
    /// This is a share and not an amount. If larger studies found the same differences, I² would be higher. To say how much
    /// the effects differ, use <see cref="BetweenStudyStandardDeviation"/>. See Higgins and Thompson (2002),
    /// https://doi.org/10.1002/sim.1186.
    /// </remarks>
    public required double ISquared { get; init; }

    /// <summary>
    /// Gets the estimated standard deviation of the true effects, on the scale of the estimates. Its usual symbol is τ. It
    /// is 0 if the estimates differ no more than chance explains.
    /// </summary>
    /// <remarks>With few studies this is a rough estimate, and 0 does not show that the effects are equal.</remarks>
    public required double BetweenStudyStandardDeviation { get; init; }

    /// <summary>Returns a confidence interval for the average effect, from the normal distribution.</summary>
    /// <remarks>
    /// The interval is too narrow with few studies, because it treats the standard deviation between studies as known. In
    /// simulations with five trials that differed, a 95% interval missed the true average 6% to 15% of the time. With two
    /// trials it could miss more than 30% of the time. See IntHout, Ioannidis and Borm (2014),
    /// https://doi.org/10.1186/1471-2288-14-25. With few studies, consider a Bayesian hierarchical model, which allows for
    /// the uncertainty of the standard deviation.
    /// It describes the average and not the effect in a new study, which can lie well outside it.
    /// </remarks>
    /// <param name="level">The confidence level, such as 0.95, strictly between 0 and 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    public (double Lower, double Upper) GetConfidenceInterval(double level = 0.95)
    {
        StudentTInference.ValidateLevel(level);
        var errors = StudentTInference.GetCentralQuantile(NormalDistribution.Standard, level);
        return StudentTInference.GetCentralInterval(Estimate, StandardError, errors);
    }
}
