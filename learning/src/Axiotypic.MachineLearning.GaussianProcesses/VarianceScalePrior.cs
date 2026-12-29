// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>A scaled inverse chi-squared prior for a variance that several parts of a model share.</summary>
/// <remarks>
/// For degrees of freedom ν₀ and scale s₀², the variance is ν₀ s₀² divided by a chi-squared variable with ν₀ degrees of
/// freedom. It carries about as much information as ν₀ earlier residuals whose mean square was s₀². The prior is proper
/// for every positive ν₀. Its mean is finite above two degrees of freedom.
/// </remarks>
public sealed class VarianceScalePrior
{
    /// <summary>Describes what is known about the variance before the data are seen.</summary>
    /// <param name="degreesOfFreedom">How much is known, as a number of earlier residuals. It can be a fraction.</param>
    /// <param name="scale">A typical value of the variance, not of the standard deviation.</param>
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

    /// <summary>Degrees of freedom ν₀.</summary>
    public double DegreesOfFreedom { get; }

    /// <summary>Scale s₀², a variance.</summary>
    public double Scale { get; }
}
