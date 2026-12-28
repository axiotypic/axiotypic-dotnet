// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Content;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>The predictions and scores from a complete validation run.</summary>
public class CrossValidationResult : IContentSource
{
    internal ThresholdCurve? Thresholds { get; init; }

    internal CrossValidationResult(ulong seed, int[] assignments, double[] predictions, double[] foldScores,
        double pooledScore, MetricScores[]? metrics = null, FoldTiming[]? timings = null)
    {
        Seed = seed;
        FoldAssignments = Array.AsReadOnly(assignments);
        Predictions = Array.AsReadOnly(predictions);
        FoldScores = Array.AsReadOnly(foldScores);
        MeanFoldScore = Mean(foldScores);
        PooledScore = pooledScore;
        Metrics = metrics is null ? [] : Array.AsReadOnly(metrics);
        Timings = timings is null ? [] : Array.AsReadOnly(timings);
    }

    // TrainingMean recovers small terms after severe cancellation. Preserve NaN and infinities too.
    internal static double Mean(double[] values) => TensorPrimitives.IsFiniteAll<double>(values)
        ? TrainingMean.Compute(values).Mean
        : Stats.Mean<double>(values);

    /// <summary>Gets the named measures, primary first, or an empty list for a single-metric delegate call.</summary>
    public IReadOnlyList<MetricScores> Metrics { get; }

    /// <summary>Gets timings in fold order, or an empty list if not requested.</summary>
    public IReadOnlyList<FoldTiming> Timings { get; }

    /// <summary>Gets the run seed, including when generated automatically.</summary>
    public ulong Seed { get; }

    /// <summary>
    /// Gets the zero-based index of the fold that held out each source row, or -1 for a row that was only trained on.
    /// </summary>
    /// <remarks>To use the same folds again, pass them to <see cref="Splits.FromAssignments"/>.</remarks>
    public IReadOnlyList<int> FoldAssignments { get; }

    /// <summary>
    /// Gets one held-out prediction per observation, in source order, or NaN for a row that was only trained on.
    /// </summary>
    /// <remarks>For a classifier, each one is the probability of the positive label.</remarks>
    public IReadOnlyList<double> Predictions { get; }

    /// <summary>Gets the score on each held-out partition in fold order.</summary>
    public IReadOnlyList<double> FoldScores { get; }

    /// <summary>Gets the unweighted mean of all fold scores.</summary>
    /// <remarks>NaN if any score is NaN, or if the scores include infinities of opposite signs.</remarks>
    public double MeanFoldScore { get; }

    /// <summary>Gets the score computed once across all held-out predictions in source order.</summary>
    public double PooledScore { get; }

    /// <summary>Describes the scores as a table with a row for each fold and a column for each measure.</summary>
    /// <remarks>
    /// Two more rows give the mean of the folds and the pooled score. A score that is undefined shows as NaN, and a note gives
    /// the reason. The table leaves out any training scores and timings.
    /// </remarks>
    /// <param name="options">The culture, the number of digits and the most folds to show. The mean and the pooled score
    /// always show.</param>
    public RichContent ToContent(ContentOptions options) => ValidationContent.Describe(this, null, options);

    /// <summary>Writes the table from <see cref="ToContent"/> as text, in the invariant culture.</summary>
    public sealed override string ToString() => TextContentWriter.Render(this);
}
