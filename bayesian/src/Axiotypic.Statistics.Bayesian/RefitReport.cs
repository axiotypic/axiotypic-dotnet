// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A LOO score before and after refitting, with every scheduled attempt in original score order.</summary>
public sealed class RefitReport
{
    internal RefitReport(PredictiveScore original, RefitAttempt[] attempts)
    {
        Original = original;
        Attempts = Array.AsReadOnly(attempts);
        Completed = attempts.Count(a => a.Status != RefitStatus.NotStarted);
        var replacements = attempts.Where(a => a.Status == RefitStatus.Succeeded)
            .ToDictionary(a => a.Original.Unit, a => a.Elpd!.Value);
        Score = original.WithExactRefits(replacements);
    }

    /// <summary>Gets the unchanged score, including all original warnings.</summary>
    public PredictiveScore Original { get; }
    /// <summary>Gets the score with checked replacements. Unresolved units keep their original estimates and warnings.</summary>
    public PredictiveScore Score { get; }
    /// <summary>Gets one result per warned unit, including any that never started.</summary>
    public IReadOnlyList<RefitAttempt> Attempts { get; }
    /// <summary>Gets the number of finished attempts, including failures and interruptions.</summary>
    public int Completed { get; }
    /// <summary>Gets whether every warned unit has a checked replacement.</summary>
    public bool IsComplete => Score.WarningCount == 0;
}
