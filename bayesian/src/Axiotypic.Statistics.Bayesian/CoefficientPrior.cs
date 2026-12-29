// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The prior of the coefficients in an analysis plan. It is data, so a plan can save it.</summary>
/// <remarks>To give each column its own prior, build a <see cref="Model"/> with <see cref="Model.CoefficientsByColumn"/>.</remarks>
public sealed class CoefficientPrior
{
    private CoefficientPrior(double mean, double standardDeviation) => (Mean, StandardDeviation) = (mean, standardDeviation);

    /// <summary>Gets the mean of each coefficient.</summary>
    public double Mean { get; }

    /// <summary>Gets the standard deviation of each coefficient.</summary>
    public double StandardDeviation { get; }

    /// <summary>Gives every coefficient the same normal prior, independent of the others. This includes the intercept.</summary>
    /// <remarks>
    /// In a logistic regression, a slope measures the change in log odds for a one-unit
    /// increase in its design column, holding the other columns fixed. With no scaling,
    /// a slope per year is twelve times the slope per month. Switching to months calls
    /// for dividing that slope's prior mean and standard deviation by twelve to keep the
    /// same prior on the yearly change. This method applies one prior to every column.
    /// Use <see cref="Model.CoefficientsByColumn"/> to change just one slope's prior.
    /// </remarks>
    /// <param name="mean">The mean, on the log odds scale.</param>
    /// <param name="standardDeviation">The standard deviation, which is positive.</param>
    /// <exception cref="ArgumentOutOfRangeException">A number is not finite, or the standard deviation is not positive.</exception>
    public static CoefficientPrior IndependentNormal(double mean, double standardDeviation) =>
        !double.IsFinite(mean) ? throw new ArgumentOutOfRangeException(nameof(mean), mean, "The mean must be finite.")
        : !double.IsFinite(standardDeviation) || standardDeviation <= 0
            ? throw new ArgumentOutOfRangeException(nameof(standardDeviation), standardDeviation, "The standard deviation must be positive and finite.")
        : new CoefficientPrior(mean, standardDeviation);
}
