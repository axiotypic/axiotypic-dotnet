// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>The latest candidate and the refit of the winner in one search.</summary>
public sealed class ValidationSearchProgress
{
    internal ValidationSearchProgress(int? candidateIndex, int foldCount, int completedFolds, bool refitStarted,
        bool refitCompleted)
    {
        CandidateIndex = candidateIndex;
        FoldCount = foldCount;
        CompletedFolds = completedFolds;
        RefitStarted = refitStarted;
        RefitCompleted = refitCompleted;
    }

    /// <summary>Gets the zero-based index of the last candidate started, or null while the search waits.</summary>
    /// <remarks>During a refit this still names the last candidate tested. Only the result names the winner.</remarks>
    public int? CandidateIndex { get; }

    /// <summary>Gets the fold count for that candidate, or zero before the first candidate starts.</summary>
    public int FoldCount { get; }

    /// <summary>Gets the number of folds scored for that candidate. The count restarts at zero for each candidate.</summary>
    public int CompletedFolds { get; }

    /// <summary>Gets whether the search started fitting the winner on all available training rows.</summary>
    public bool RefitStarted { get; }

    /// <summary>Gets whether the fit returned a model. An outer fold still has to predict and score its test rows.</summary>
    public bool RefitCompleted { get; }
}
