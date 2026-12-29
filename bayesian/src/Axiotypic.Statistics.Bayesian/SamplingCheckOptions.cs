// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Limits for <see cref="ParameterDraws.CheckSampling"/>. A value on a limit is acceptable.</summary>
public sealed class SamplingCheckOptions
{
    /// <summary>Sets the limits for retained draws, excluding warm-up.</summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A limit is negative or non-finite, or the R-hat limit is less than one.
    /// </exception>
    public SamplingCheckOptions(double maxRHat = 1.01, int minEssPerChain = 100, double minEbfmi = 0.3,
        int maxDivergencesPerChain = 0, int maxDepthHitsPerChain = 0)
    {
        if (!double.IsFinite(maxRHat) || maxRHat < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxRHat));
        }

        if (!double.IsFinite(minEbfmi) || minEbfmi < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(minEbfmi));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(minEssPerChain);
        ArgumentOutOfRangeException.ThrowIfNegative(maxDivergencesPerChain);
        ArgumentOutOfRangeException.ThrowIfNegative(maxDepthHitsPerChain);
        MaxRHat = maxRHat;
        MinEssPerChain = minEssPerChain;
        MinEbfmi = minEbfmi;
        MaxDivergencesPerChain = maxDivergencesPerChain;
        MaxDepthHitsPerChain = maxDepthHitsPerChain;
    }

    /// <summary>Gets the upper limit on rank-normalized split R-hat for each quantity.</summary>
    public double MaxRHat { get; }

    /// <summary>Gets the minimum bulk and tail ESS per chain. Each pooled ESS must reach this times the chain count.</summary>
    public int MinEssPerChain { get; }

    /// <summary>Gets the lower limit on E-BFMI for each chain.</summary>
    public double MinEbfmi { get; }

    /// <summary>Gets the number of divergent transitions allowed in each chain.</summary>
    public int MaxDivergencesPerChain { get; }

    /// <summary>Gets the number of transitions allowed to stop at the depth limit in each chain.</summary>
    public int MaxDepthHitsPerChain { get; }
}
