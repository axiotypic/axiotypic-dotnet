// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

/// <summary>Latest importance update. Original, input and output draw counts are per chain.</summary>
public sealed record UpdateDiagnostics(uint Update, int OriginalDraws, int InputDraws, int OutputDraws, ulong Seed, WeightCheck WeightCheck)
{
    /// <summary>Whether selection alone discarded raw weights that had failed an earlier check.</summary>
    /// <remarks>An import can leave out earlier updates. <see cref="ImportedRun.HasUnknownUpdates"/> shows this.</remarks>
    public bool EarlierWeightFailure { get; internal init; }

    /// <summary>Whether this check or an earlier failed resampling step calls for a joint refit.</summary>
    public bool RefitRecommended => EarlierWeightFailure || !WeightCheck.Passed;
}
