// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning;

/// <summary>The fold counts and searches at the time of one read.</summary>
public sealed class ValidationSnapshot
{
    internal ValidationSnapshot(long foldCount, long completedFolds, int candidateCount, ValidationSearchProgress[] searches)
    {
        FoldCount = foldCount;
        CompletedFolds = completedFolds;
        CandidateCount = candidateCount;
        Searches = ImmutableCollectionsMarshal.AsImmutableArray(searches);
    }

    /// <summary>Gets the number of folds to score, excluding refits.</summary>
    /// <remarks>CrossValidate counts one split. SelectBest counts that split once per candidate.
    /// EvaluateSelection counts only outer folds. Repeated runs include all repetitions.
    /// Curves count every split at every point.</remarks>
    public long FoldCount { get; }

    /// <summary>Gets the number of those folds that finished prediction and all requested fold scores.</summary>
    public long CompletedFolds { get; }

    /// <summary>Gets the number of candidates per search or points per curve, or zero for a fixed plan.</summary>
    public int CandidateCount { get; }

    /// <summary>Gets one entry for SelectBest or a curve, one per outer fold in fold order for EvaluateSelection,
    /// or an empty list for CrossValidate. Repeated nested searches follow outer repetition then split order.</summary>
    public IReadOnlyList<ValidationSearchProgress> Searches { get; }
}
