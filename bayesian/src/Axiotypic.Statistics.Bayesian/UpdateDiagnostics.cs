// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Latest importance update. Original, input and output draw counts are per chain.</summary>
public sealed record UpdateDiagnostics(uint Update, int OriginalDraws, int InputDraws, int OutputDraws, ulong Seed, WeightCheck WeightCheck)
{
    /// <summary>Whether an earlier weight check failed and nothing has repaired the draws since.</summary>
    /// <remarks>
    /// Selection alone repairs nothing. Neither do moves that left more than a quarter of the draws of a chain in place.
    /// With a fixed step size, this share is an estimate from <see cref="MoveDiagnostics.MeanAcceptance"/> over all chains.
    /// An import can leave out earlier updates. <see cref="ImportedRun.HasUnknownUpdates"/> shows this.
    /// </remarks>
    public bool EarlierWeightFailure { get; internal init; }

    /// <summary>Whether this check or an earlier failed resampling step calls for a joint refit.</summary>
    public bool RefitRecommended => EarlierWeightFailure || !WeightCheck.Passed;
}
