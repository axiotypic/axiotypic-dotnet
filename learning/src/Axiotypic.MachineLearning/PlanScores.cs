// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning;

/// <summary>The scores of one of the plans that were compared.</summary>
public sealed class PlanScores
{
    internal PlanScores(IReadOnlyList<MetricScores> metrics, IReadOnlyList<FoldTiming> timings)
    {
        Metrics = metrics;
        Timings = timings;
        FoldScores = ImmutableCollectionsMarshal.AsImmutableArray<double>(
            [.. metrics[0].FoldScores.Select(score => score.Value)]);
        MeanFoldScore = metrics[0].MeanFoldScore;
        PooledScore = metrics[0].PooledScore.Value;
    }

    internal PlanScores(CrossValidationResult report)
    {
        FoldScores = report.FoldScores;
        MeanFoldScore = report.MeanFoldScore;
        PooledScore = report.PooledScore;
        Metrics = report.Metrics;
        Timings = report.Timings;
        Thresholds = report.Thresholds;
    }

    /// <summary>Gets the pooled cutoff search for this plan, or null for a fixed score.</summary>
    /// <remarks>When a cutoff was chosen, each fold score uses that same cutoff. It can be undefined
    /// on one fold even if the pooled score is defined.</remarks>
    public ThresholdCurve? Thresholds { get; }

    /// <summary>Gets the named measures, primary first, or an empty list for a single-metric delegate call.</summary>
    public IReadOnlyList<MetricScores> Metrics { get; }

    /// <summary>Gets timings in fold order, or an empty list if not requested.</summary>
    public IReadOnlyList<FoldTiming> Timings { get; }

    /// <summary>Gets the score on each held-out partition in fold order.</summary>
    public IReadOnlyList<double> FoldScores { get; }

    /// <summary>Gets the unweighted mean of all fold scores.</summary>
    public double MeanFoldScore { get; }

    /// <summary>Gets the score computed once across all held-out predictions in source order.</summary>
    public double PooledScore { get; }
}
