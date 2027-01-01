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
    /// Gets the standard error of <see cref="Estimate"/> by the method of Hartung and Knapp, which measures how far the
    /// estimates lie from their average. It is 0 if they are all equal. See <see cref="GetHartungKnappInterval"/>.
    /// </summary>
    public required double HartungKnappStandardError { get; init; }

    /// <summary>
    /// Gets the number of studies less one, which is the degrees of freedom of <see cref="Q"/> and of
    /// <see cref="GetHartungKnappInterval"/>.
    /// </summary>
    public required int DegreesOfFreedom { get; init; }

    /// <summary>
    /// Gets Cochran's Q: the sum of the squared distances of the estimates from their average, each in standard errors of
    /// its study. This average weights each study by one over its squared standard error.
    /// </summary>
    /// <remarks>
    /// If all studies had the same true effect, Q would be about <see cref="DegreesOfFreedom"/>. A larger value suggests that
    /// they differ. With few studies, a value near that number says little, because Q then varies widely by chance.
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
    /// https://doi.org/10.1186/1471-2288-14-25. With few studies, use <see cref="GetHartungKnappInterval"/>, or a Bayesian
    /// hierarchical model, which allows for the uncertainty of the standard deviation.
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

    /// <summary>
    /// Returns the confidence interval of Hartung and Knapp for the average effect. With few studies that differ, it contains
    /// the true average more often than <see cref="GetConfidenceInterval"/> does.
    /// </summary>
    /// <remarks>
    /// The interval uses <see cref="HartungKnappStandardError"/> and a t distribution with <see cref="DegreesOfFreedom"/>. If
    /// all studies are equally precise, it is the interval of a t-test on the estimates, and it contains the true average as
    /// often as the level says. See Hartung and Knapp (2001), https://doi.org/10.1002/sim.791.
    /// If some studies are much more precise than others, it can still be too narrow. In the simulations with five trials that
    /// <see cref="GetConfidenceInterval"/> describes, a 95% interval missed the true average 5% to 10% of the time.
    /// With only two or three studies, it can be too wide to be of use.
    /// If the estimates happen to lie close together, it can be narrower than the other interval, and it has no width if they
    /// are all equal. That does not make the average more certain, so do not rely on the narrower of the two. Röver, Knapp and
    /// Friede (2015), https://doi.org/10.1186/s12874-015-0091-1, describe both problems.
    /// </remarks>
    /// <param name="level">The confidence level, such as 0.95, strictly between 0 and 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    public (double Lower, double Upper) GetHartungKnappInterval(double level = 0.95)
    {
        return StudentTInference.GetConfidenceInterval(
            level, Estimate, HartungKnappStandardError, DegreesOfFreedom, AlternativeHypothesis.TwoSided);
    }
}
