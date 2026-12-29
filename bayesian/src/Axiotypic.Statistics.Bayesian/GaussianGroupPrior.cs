// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Scale priors in local column order and an optional joint correlation prior.</summary>
/// <remarks>
/// For a varying intercept and slope, give the two priors in the order of the columns in the group design.
/// A positive correlation means groups with higher intercepts tend to have larger slope coefficients.
/// A scale is the standard deviation of the group effects. Its prior can be any continuous distribution that gives only
/// positive values, such as <see cref="HalfNormal"/> or <see cref="LogNormal"/>.
/// </remarks>
public sealed class GaussianGroupPrior
{
    private GaussianGroupPrior(RealDistribution[] scales, CorrelationPrior? correlation)
    {
        ArgumentNullException.ThrowIfNull(scales);
        if (scales.Length == 0 || Array.Exists(scales, scale => scale is null))
        {
            throw new ArgumentException("Supply one prior per group scale.", nameof(scales));
        }

        if (Array.Exists(scales, scale => !scale.Support.IsPositive))
        {
            throw new ArgumentException("A group scale needs a prior that gives only positive values.", nameof(scales));
        }

        Scales = Array.AsReadOnly(scales.ToArray());
        Correlation = correlation;
    }

    /// <summary>Gets the priors in local column order.</summary>
    public IReadOnlyList<RealDistribution> Scales { get; }
    /// <summary>Gets the correlation prior, or null for independent deviations.</summary>
    public CorrelationPrior? Correlation { get; }

    /// <summary>Specifies conditionally independent deviations.</summary>
    /// <exception cref="ArgumentException">A prior is missing, or can give a value that is not positive.</exception>
    public static GaussianGroupPrior Diagonal(params RealDistribution[] scales) => new(scales, null);

    /// <summary>Specifies one correlation matrix shared across all groups.</summary>
    /// <exception cref="ArgumentException">A prior is missing, or can give a value that is not positive.</exception>
    public static GaussianGroupPrior Correlated(RealDistribution[] scales, CorrelationPrior correlation)
    {
        ArgumentNullException.ThrowIfNull(correlation);
        return new GaussianGroupPrior(scales, correlation);
    }
}
