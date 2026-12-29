// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>A scaled inverse chi-squared prior for a variance that several parts of a model share.</summary>
/// <remarks>
/// For degrees of freedom ν₀ and scale s₀², the variance is ν₀ s₀² divided by a chi-squared variable with ν₀ degrees of
/// freedom. Think of ν₀ as the weight of earlier information and s₀² as its mean squared residual.
/// With n training rows, the updated scale gives weight ν₀ to the prior scale and n to the average
/// squared residual after accounting for the kernel and noise.
/// <para>
/// The scale and the mean of this distribution differ. For ν₀ above 2 the prior mean of the variance
/// is <c>ν₀ s₀² / (ν₀ − 2)</c>. For example, <c>new VarianceScalePrior(4, 1)</c> has scale 1 and mean 2.
/// At or below 2 there is no finite prior mean, although the updated distribution can have one.
/// </para>
/// </remarks>
public sealed class VarianceScalePrior
{
    /// <summary>Describes what is known about the variance before the data are seen.</summary>
    /// <param name="degreesOfFreedom">How much is known, as a number of earlier residuals. It can be a fraction.</param>
    /// <param name="scale">A finite positive value in variance units. Square a typical standard deviation
    /// to express it on this scale.</param>
    /// <exception cref="ArgumentOutOfRangeException">The degrees of freedom are outside 0.01 to 10¹², or the scale is not
    /// positive and finite.</exception>
    public VarianceScalePrior(double degreesOfFreedom, double scale)
    {
        if (!(degreesOfFreedom >= 0.01 && degreesOfFreedom <= 1e12))
        {
            throw new ArgumentOutOfRangeException(nameof(degreesOfFreedom), degreesOfFreedom,
                "The degrees of freedom must be between 0.01 and 1e12.");
        }

        if (!(scale > 0) || !double.IsFinite(scale))
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The scale must be positive and finite.");
        }

        DegreesOfFreedom = degreesOfFreedom;
        Scale = scale;
    }

    /// <summary>Prior degrees of freedom ν₀. Each training row adds one when fitting.</summary>
    public double DegreesOfFreedom { get; }

    /// <summary>Scale s₀², a variance.</summary>
    public double Scale { get; }
}
