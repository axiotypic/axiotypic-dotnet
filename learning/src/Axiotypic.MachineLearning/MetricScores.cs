// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning;

/// <summary>The results for one named measure on one plan or selection procedure.</summary>
public sealed class MetricScores
{
    internal MetricScores(ValidationScore score, ScoreValue[] folds, ScoreValue pooled, ScoreValue[] training)
    {
        Score = score;
        FoldScores = ImmutableCollectionsMarshal.AsImmutableArray(folds);
        PooledScore = pooled;
        MeanFoldScore = CrossValidationResult.Mean(Array.ConvertAll(folds, fold => fold.Value));
        TrainingScores = ImmutableCollectionsMarshal.AsImmutableArray(training);
    }

    /// <summary>Gets the measure and its comparison rule.</summary>
    public ValidationScore Score { get; }

    /// <summary>Gets the held-out scores by zero-based fold number, including any undefined scores.</summary>
    public IReadOnlyList<ScoreValue> FoldScores { get; }

    /// <summary>Gets the score on all held-out rows together, in source order.</summary>
    public ScoreValue PooledScore { get; }

    /// <summary>Gets the unweighted mean. An undefined fold makes this mean undefined too.</summary>
    public double MeanFoldScore { get; }

    /// <summary>Gets the value used to compare candidates when this measure is primary.</summary>
    public double ComparedValue => Score.Compared == ComparedScore.Pooled ? PooledScore.Value : MeanFoldScore;

    /// <summary>Gets scores on each fold's own training rows, in fold order, or an empty list if not requested.</summary>
    public IReadOnlyList<ScoreValue> TrainingScores { get; }
}
