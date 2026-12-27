// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Learning;

/// <summary>The scores of one of the plans that were compared.</summary>
public sealed class PlanScores
{
    internal PlanScores(CrossValidationResult report)
    {
        FoldScores = report.FoldScores;
        MeanFoldScore = report.MeanFoldScore;
        PooledScore = report.PooledScore;
    }

    /// <summary>Gets the score on each held-out partition in fold order.</summary>
    public IReadOnlyList<double> FoldScores { get; }

    /// <summary>Gets the unweighted mean of all fold scores.</summary>
    public double MeanFoldScore { get; }

    /// <summary>Gets the score computed once across all held-out predictions in source order.</summary>
    public double PooledScore { get; }
}
