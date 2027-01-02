// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Content;
using Axiotypic.Statistics;

namespace Axiotypic.MachineLearning;

/// <summary>The predictions and scores from a complete validation run.</summary>
/// <remarks>
/// <para>For several named scores, the score properties on this result refer to the primary measure. Use
/// <see cref="Metrics"/> for the full list.</para>
/// <para><see cref="MeanFoldScore"/> gives each fold one vote. <see cref="PooledScore"/> applies the metric once to all
/// test predictions. Even equal-sized folds can give different results. For example, if every error in one fold is 0
/// and every error in the other is 4, the mean of the two root mean squared errors is 2. The pooled score is √((0² +
/// 4²) / 2), about 2.83.</para>
/// </remarks>
public class CrossValidationResult : IContentSource
{
    internal ThresholdCurve? Thresholds { get; init; }

    // Plans and folds share these two labels. They can differ in the threshold, so only the labels are public.
    internal LabelRule? Labels { get; init; }

    internal CrossValidationResult(ulong seed, int[] assignments, double[] predictions, double[] foldScores,
        double pooledScore, MetricScores[]? metrics = null, FoldTiming[]? timings = null)
    {
        Seed = seed;
        FoldAssignments = ImmutableCollectionsMarshal.AsImmutableArray(assignments);
        Predictions = ImmutableCollectionsMarshal.AsImmutableArray(predictions);
        FoldScores = ImmutableCollectionsMarshal.AsImmutableArray(foldScores);
        MeanFoldScore = Mean(foldScores);
        PooledScore = pooledScore;
        Metrics = metrics is null ? [] : ImmutableCollectionsMarshal.AsImmutableArray(metrics);
        Timings = timings is null ? [] : ImmutableCollectionsMarshal.AsImmutableArray(timings);
    }

    // TrainingMean recovers small terms after severe cancellation. Preserve NaN and infinities too.
    internal static double Mean(double[] values) => TensorPrimitives.IsFiniteAll<double>(values)
        ? TrainingMean.Compute(values).Mean
        : Stats.Mean<double>(values);

    /// <summary>Gets the named measures, primary first, or an empty list if the caller passed a metric without a
    /// name.</summary>
    /// <remarks>A call that leaves out the measure lists <see cref="ValidationScore.RootMeanSquaredError"/>. A delegate
    /// has no name, so the list is empty even for a built-in function such as <c>Metrics.MeanAbsoluteError</c>. To name
    /// a metric, wrap it in a <see cref="ValidationScore"/>. The list is also empty in the outer result of
    /// <c>EvaluateThreshold</c>, although the objective of a <see cref="ThresholdSearch"/> has a name. The report then
    /// shows the objective as <c>Score</c>.</remarks>
    public IReadOnlyList<MetricScores> Metrics { get; }

    /// <summary>Gets timings in fold order, or an empty list if not requested.</summary>
    public IReadOnlyList<FoldTiming> Timings { get; }

    /// <summary>Gets the label that the probabilities are about, or null unless the plan is a classifier for two
    /// labels.</summary>
    /// <remarks>Scores count this label as 1 and the other as 0. Each outer fold of a nested search can choose its own
    /// threshold, which is in <see cref="FoldSelection.LabelRule"/>.</remarks>
    public double? PositiveLabel => Labels?.PositiveLabel;

    /// <summary>Gets the other label, or null unless the plan is a classifier for two labels.</summary>
    public double? NegativeLabel => Labels?.NegativeLabel;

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
    /// <remarks>For a classifier, each one is the probability of <see cref="PositiveLabel"/>.</remarks>
    public IReadOnlyList<double> Predictions { get; }

    // The same values without a copy. With several classes, they are the rows of a matrix with one column per class.
    internal ReadOnlySpan<double> PredictionValues => ((ImmutableArray<double>)Predictions).AsSpan();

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
    /// shown. Both summaries still cover every fold, and so do the notes about undefined scores. A terminal that is
    /// too narrow leaves out measures from the middle and says how many.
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
        List<RichText> notes = Labels is null ? [] : [Labels.DescribeLabels()];
        if (selections is not null)
        {
            columns.Add(new("Plan", row => row < 0 ? null : selections[row].BestIndex));
            notes.Add("Plan is the zero-based index chosen for each outer fold.");
            if (selections.Any(selection => selection.LabelRule is not null))
            {
                columns.Add(new("Threshold", row => row < 0 ? null : selections[row].LabelRule?.Threshold));
                notes.Add("Threshold is the probability cutoff chosen for each outer fold.");
            }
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
            notes.AddRange(DescribeUndefined("Score", [.. FoldScores.Append(PooledScore).Select(score => (score, (string?)null))]));
        }

        foreach (var metric in Metrics)
        {
            columns.Add(new(metric.Score.Name, row => row switch
            {
                MeanRow => metric.MeanFoldScore,
                PooledRow => metric.PooledScore.Value,
                _ => metric.FoldScores[row].Value,
            }));

            notes.AddRange(DescribeUndefined(metric.Score.Name,
                [.. metric.FoldScores.Append(metric.PooledScore).Select(score => (score.Value, score.UndefinedReason))]));
        }

        if (FoldScores.Any(double.IsNaN) || Metrics.Any(metric => metric.FoldScores.Any(score => double.IsNaN(score.Value))))
        {
            notes.Add("If a fold is undefined, so is the mean.");
        }

        // A single fold has no spread to misread.
        if (count > 1)
        {
            notes.Add("Fold scores are not independent. Their spread is not a standard error.");
        }

        return RichContent.Create(new TableBlock(TableBlock.Create(options, rows, [.. columns]))
        {
            Title = selections is null ? "Cross-validation" : "Nested cross-validation",
            Notes = [.. notes],
            OmittedRows = shown < count ? new OmittedRows(first, count - shown) : null,
            CanDropColumns = true,
        });
    }

    // Says where a measure has no score, with a note for each reason. The pooled score comes after the folds.
    private static IEnumerable<RichText> DescribeUndefined(string name, (double Value, string? Reason)[] scores)
    {
        // Leaving out one row at a time makes a fold for each row, so a note cannot name them all.
        const int MostNamed = 10;
        var pooled = scores.Length - 1;
        foreach (var group in Enumerable.Range(0, scores.Length).Where(i => double.IsNaN(scores[i].Value))
            .GroupBy(i => scores[i].Reason))
        {
            int[] folds = [.. group.Where(i => i != pooled)];
            var numbers = string.Join(", ", folds.Take(MostNamed).Select(fold => fold.ToString(CultureInfo.InvariantCulture)));
            var more = folds.Length > MostNamed
                ? string.Create(CultureInfo.InvariantCulture, $" and {folds.Length - MostNamed} more")
                : "";
            string[] places =
            [
                .. folds.Length == 0 ? [] : (string[])[$"{(folds.Length == 1 ? "fold" : "folds")} {numbers}{more}"],
                .. group.Contains(pooled) ? (string[])["the pooled score"] : [],
            ];
            yield return $"{name} is undefined for {string.Join(" and for ", places)}. {group.Key}".TrimEnd();
        }
    }
}
