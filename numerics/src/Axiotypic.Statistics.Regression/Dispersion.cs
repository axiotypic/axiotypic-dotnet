// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Statistics.Regression;

/// <summary>How to set the dispersion, which multiplies the variance law of a model.</summary>
/// <remarks>
/// <para>
/// The coefficients do not depend on the dispersion, but every standard error is proportional to its square root. Give one of
/// these to <see cref="ExtendedGlmFit.WithDispersion"/>.
/// </para>
/// <para>
/// Both estimates assume that the link, the predictors and the variance law are right. A missing predictor also makes the
/// residuals larger, and an estimate cannot tell that from extra variation.
/// </para>
/// </remarks>
public sealed class Dispersion
{
    private Dispersion(string name, double? value = null) => (Name, FixedValue) = (name, value);

    /// <summary>Estimates the dispersion from the squared residuals.</summary>
    /// <remarks>
    /// Each squared residual is multiplied by its weights and divided by the variance law at its fitted mean. The sum is the
    /// Pearson statistic, and the estimate is this sum divided by the degrees of freedom. It needs only a correct mean and
    /// variance, and it is close to the dispersion on average even if the counts are small. That makes it the usual choice.
    /// See section 4.5.2 of <see href="https://doi.org/10.1007/978-1-4899-3242-6">McCullagh and Nelder (1989)</see>.
    /// </remarks>
    public static Dispersion Pearson { get; } = new("Pearson");

    /// <summary>Estimates the dispersion as the deviance divided by the degrees of freedom.</summary>
    /// <remarks>
    /// For a Gaussian model this is the same as <see cref="Pearson"/>. For counts it can be far from the dispersion, even with
    /// many rows, if the expected counts are small. For gamma data it is very sensitive to observations near zero.
    /// </remarks>
    public static Dispersion Deviance { get; } = new("deviance");

    /// <summary>Uses a known dispersion instead of an estimate.</summary>
    /// <remarks>
    /// A value of 1 gives the standard errors of a binomial, Poisson or exponential model. For a Gaussian model it is the
    /// variance of an observation with a precision of one. The tests then use a normal or a chi-squared distribution.
    /// </remarks>
    /// <param name="value">A positive number.</param>
    /// <exception cref="ArgumentOutOfRangeException">The value is not positive and finite.</exception>
    public static Dispersion Fixed(double value) => value > 0 && double.IsFinite(value) ? new("fixed", value)
        : throw new ArgumentOutOfRangeException(nameof(value), value, "The dispersion must be positive and finite.");

    /// <summary>Gets the name used in messages.</summary>
    public string Name { get; }

    /// <summary>Gets the known dispersion, or null if the data give an estimate.</summary>
    public double? FixedValue { get; }

    /// <summary>Returns the name, with the value of a known dispersion.</summary>
    public override string ToString() =>
        FixedValue is { } value ? string.Create(CultureInfo.InvariantCulture, $"{Name} at {value}") : Name;
}
