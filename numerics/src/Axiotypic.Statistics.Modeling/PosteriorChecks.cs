// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>What a <see cref="RegressionPredictor"/> records about the sampling of its draws.</summary>
/// <remarks>
/// These are the only diagnostics in the file of a predictor. They tell a sound fit from one that failed. To find the cause of a
/// problem, use the full fit.
/// </remarks>
public sealed class PosteriorChecks
{
    internal PosteriorChecks(int divergences, double? rankNormalizedRHat, double? bulkEffectiveSampleSize,
        double? tailEffectiveSampleSize, bool isModelProved)
    {
        Divergences = divergences;
        RankNormalizedRHat = rankNormalizedRHat;
        BulkEffectiveSampleSize = bulkEffectiveSampleSize;
        TailEffectiveSampleSize = tailEffectiveSampleSize;
        IsModelProved = isModelProved;
    }

    /// <summary>Gets the number of divergent transitions of the original fit, without its warm-up.</summary>
    /// <remarks>At a divergence, the sampler could not follow the shape of the posterior, so the draws can miss a part of it.</remarks>
    public int Divergences { get; }

    /// <summary>Gets the largest rank-normalized R-hat of any number in the predictor, or null if none has one.</summary>
    /// <remarks>
    /// It compares the chains. A value near 1 means that they agree. It is infinite if each chain stayed at one value and these
    /// values differ. Weighted draws have none.
    /// </remarks>
    public double? RankNormalizedRHat { get; }

    /// <summary>Gets the smallest bulk effective sample size of any number in the predictor, or null if none has one.</summary>
    /// <remarks>It says how many independent draws would describe the center of the posterior as well. Weighted and resampled
    /// draws have none.</remarks>
    public double? BulkEffectiveSampleSize { get; }

    /// <summary>Gets the smallest tail effective sample size of any number in the predictor, or null if none has one.</summary>
    /// <remarks>It does the same for the outer 5% on each side. Weighted and resampled draws have none.</remarks>
    public double? TailEffectiveSampleSize { get; }

    /// <summary>Gets whether the library knew that the draws came from the model that made the predictor.</summary>
    /// <remarks>
    /// It is false if the draws came from a file and the caller declared the model again. The library then compared the names, the
    /// sizes and the schemas, and not the priors or the training data.
    /// </remarks>
    public bool IsModelProved { get; }
}
