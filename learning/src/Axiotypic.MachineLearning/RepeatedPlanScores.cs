// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning;

/// <summary>The scores of one candidate across repetitions. Each repetition has equal weight.</summary>
public sealed class RepeatedPlanScores
{
    internal RepeatedPlanScores(PlanScores[] repetitions, double? meanPooledScore, double? meanFoldScore)
    {
        Repetitions = ImmutableCollectionsMarshal.AsImmutableArray(repetitions);
        MeanPooledScore = meanPooledScore ?? CrossValidationResult.Mean(Array.ConvertAll(repetitions, r => r.PooledScore));
        MeanFoldScore = meanFoldScore ?? CrossValidationResult.Mean(Array.ConvertAll(repetitions, r => r.MeanFoldScore));
    }

    /// <summary>Gets all measures and any requested training scores and timings in repetition order.</summary>
    public IReadOnlyList<PlanScores> Repetitions { get; }

    /// <summary>Gets the mean of the primary pooled scores. Each tested row counts once within a repetition.</summary>
    public double MeanPooledScore { get; }

    /// <summary>Gets the mean of the repetitions' mean primary split scores.</summary>
    public double MeanFoldScore { get; }

    /// <summary>Gets the mean used to compare plans under the primary measure's comparison rule.</summary>
    public double ComparedValue => Repetitions[0].Metrics[0].Score.Compared == ComparedScore.Pooled
        ? MeanPooledScore : MeanFoldScore;
}
