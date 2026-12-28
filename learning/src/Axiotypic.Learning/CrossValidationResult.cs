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

    /// <summary>Shows held-out scores by fold, followed by the mean of the folds and the pooled score.</summary>
    /// <remarks>
    /// Named measures appear in request order. <see cref="ContentOptions.MaxRows"/> limits the number of folds
    /// shown. Both summaries still cover every fold.
    /// </remarks>
    public RichContent ToContent(ContentOptions options) => DescribeScores(options, null);

    /// <summary>Writes the scores as plain text with the invariant culture and default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);

    internal RichContent DescribeScores(ContentOptions options, IReadOnlyList<FoldSelection>? selections)
    {
        ArgumentNullException.ThrowIfNull(options);

        // Fold numbers are zero-based. Keep the first and last folds, then both summaries.
        const int MeanRow = -1;
        const int PooledRow = -2;
        var count = FoldScores.Count;
        var shown = Math.Min(count, options.MaxRows ?? count);
        var last = shown / 2;
        var first = shown - last;
        int[] rows = [.. Enumerable.Range(0, first), .. Enumerable.Range(count - last, last), MeanRow, PooledRow];

        List<ContentColumn<int>> columns =
        [
            new("Fold", row => row switch { MeanRow => "Mean", PooledRow => "Pooled", _ => row }),
        ];
        List<RichText> notes = [];
        if (selections is not null)
        {
            columns.Add(new("Plan", row => row < 0 ? null : selections[row].BestIndex));
            notes.Add("Plan is the zero-based index chosen for each outer fold.");
        }

        if (Metrics.Count == 0)
        {
            // A delegate supplied without a ValidationScore has no metric name.
            columns.Add(new("Score", row => row switch
            {
                MeanRow => MeanFoldScore,
                PooledRow => PooledScore,
                _ => FoldScores[row],
            }));
        }

        foreach (var metric in Metrics)
        {
            columns.Add(new(metric.Score.Name, row => row switch
            {
                MeanRow => metric.MeanFoldScore,
                PooledRow => metric.PooledScore.Value,
                _ => metric.FoldScores[row].Value,
            }));

            var reasons = metric.FoldScores.Append(metric.PooledScore)
                .Select(score => score.UndefinedReason).OfType<string>().Distinct(StringComparer.Ordinal);
            foreach (var reason in reasons)
            {
                notes.Add(options.Text($"{metric.Score.Name} is undefined for some scores. {reason}"));
            }
        }

        notes.Add("Fold scores are not independent. Their spread is not a standard error.");
        return RichContent.Create(new TableBlock(TableBlock.Create(options, rows, [.. columns]))
        {
            Title = selections is null ? "Cross-validation" : "Nested cross-validation",
            Notes = [.. notes],
            Omitted = shown < count ? new OmittedRows(first, count - shown) : null,
        });
    }
}
