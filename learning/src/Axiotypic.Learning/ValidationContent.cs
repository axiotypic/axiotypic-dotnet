// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;

namespace Axiotypic.Learning;

/// <summary>Describes validation scores as a table. Every number comes from a public member of the result.</summary>
internal static class ValidationContent
{
    // A note names this many folds at most, because leaving out one row at a time makes a fold for each row.
    private const int MostNamedFolds = 10;

    // Styled text and not a string or a double, so that no formatter or culture changes it.
    private static readonly RichText s_nan = "NaN";
    private static readonly RichText s_mean = "Mean";
    private static readonly RichText s_pooled = "Pooled";

    /// <summary>Describes the scores, with a row for each fold, then their mean and the pooled score.</summary>
    /// <param name="result">The scores.</param>
    /// <param name="selections">The choice made in each fold, or <see langword="null"/> if there was none.</param>
    /// <param name="options">The culture and the limits.</param>
    public static RichContent Describe(CrossValidationResult result, IReadOnlyList<FoldSelection>? selections, ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var folds = result.FoldScores.Count;
        Measure[] measures = result.Metrics.Count is 0
            ? [new("Score", result.FoldScores, result.MeanFoldScore, result.PooledScore)]
            : [.. result.Metrics.Select(metric => new Measure(metric))];

        // After the folds come two more rows.
        var (mean, pooled) = (folds, folds + 1);
        List<ContentColumn<int>> columns =
        [
            new("Fold", row => row == mean ? s_mean : row == pooled ? s_pooled : row) { Alignment = CellAlignment.Start },
            .. measures.Select(measure => new ContentColumn<int>(measure.Name, row => Cell(
                row == mean ? measure.Mean : row == pooled ? measure.Pooled : measure.Folds[row])) { Alignment = CellAlignment.End }),
        ];
        var tunedThreshold = false;
        if (selections is not null)
        {
            // These come last. A terminal that is too narrow leaves out columns from the middle, so it keeps the choice.
            columns.Add(new("Plan", row => row < folds ? selections[row].BestIndex : null) { Alignment = CellAlignment.End });
            tunedThreshold = selections.Any(selection => selection.LabelRule is not null);
            if (tunedThreshold)
            {
                columns.Add(new("Threshold", row => row < folds ? selections[row].LabelRule?.Threshold : null) { Alignment = CellAlignment.End });
            }
        }

        var shown = Math.Min(folds, options.MaxRows ?? folds);
        var first = (shown + 1) / 2;
        var table = TableBlock.Create(
            options,
            [.. Enumerable.Range(0, shown).Select(row => row < first ? row : row + folds - shown), mean, pooled],
            [.. columns]);
        var content = RichContent.Create(new TableBlock(table)
        {
            Title = selections is null ? "Validation scores" : "Nested validation scores",
            Notes = [.. Notes(result, measures, selections is not null, tunedThreshold, options)],
            Omitted = shown == folds ? null : new OmittedRows(first, folds - shown),
            CanDropColumns = true,
        });

        // One fold has no spread to misread.
        return folds < 2 ? content : content.Add(new CalloutBlock(CalloutKind.Note,
            "The scores of the folds are not independent, because the rows that one fold tests help to train the models of the "
            + "others. Do not use the spread of the scores as a standard error."));
    }

    private static object Cell(double score) => double.IsNaN(score) ? s_nan : score;

    private static IEnumerable<RichText> Notes(CrossValidationResult result, Measure[] measures, bool isNested, bool tunedThreshold,
        ContentOptions options)
    {
        var (rows, folds) = (result.Predictions.Count, result.FoldScores.Count);
        yield return options.Text(
            $"{rows:N0} {(rows is 1 ? "row" : "rows")}, {folds:N0} {(folds is 1 ? "fold" : "folds")}, seed {result.Seed}.");
        if (result.FoldAssignments.Contains(FoldAssignment.NotHeldOut))
        {
            yield return "Some rows were only used for training, so no score counts them.";
        }

        yield return isNested
            ? "Folds and plans are numbered from 0. Each fold chose its own plan without its test rows."
            : "Folds are numbered from 0.";
        if (tunedThreshold)
        {
            yield return "Each fold also chose the threshold that turns a probability into a label.";
        }

        yield return "The pooled score is computed once, from the predictions for the test rows of all folds together.";
        if (result.Metrics.Count is 0)
        {
            yield return "The result does not hold the name of the metric.";
        }

        // Measures often share a reason, such as a fold in which every row has weight 0.
        foreach (var group in measures.SelectMany(Undefined).GroupBy(item => (item.Places, item.Reason)))
        {
            string[] names = [.. group.Select(item => item.Name)];
            yield return $"{Join(names)} {(names.Length is 1 ? "is" : "are")} NaN {group.Key.Places}. {group.Key.Reason}";
        }

        if (Array.Exists(measures, measure => measure.Folds.Any(double.IsNaN)))
        {
            yield return "If a fold is NaN, the mean of the folds is NaN too.";
        }

        foreach (var measure in measures)
        {
            if (double.IsNaN(measure.Mean) && !measure.Folds.Any(double.IsNaN))
            {
                yield return $"The mean of the folds is NaN for {measure.Name}, because its scores include infinities of opposite signs.";
            }
        }
    }

    /// <summary>Where a measure has no score, with an item for each reason.</summary>
    private static IEnumerable<(string Name, string Places, string Reason)> Undefined(Measure measure)
    {
        var folds = Enumerable.Range(0, measure.Folds.Count).Where(fold => double.IsNaN(measure.Folds[fold]))
            .Select(fold => (Fold: fold, Reason: measure.Reason(fold)));
        if (double.IsNaN(measure.Pooled))
        {
            folds = folds.Append((Fold: -1, Reason: measure.PooledReason));
        }

        foreach (var group in folds.GroupBy(item => item.Reason, item => item.Fold))
        {
            int[] numbers = [.. group.Where(fold => fold >= 0)];
            string[] places =
            [
                .. numbers.Length is 0 ? [] : (string[])[Name(numbers, measure.Folds.Count)],
                .. group.Contains(-1) ? (string[])["in the pooled score"] : [],
            ];
            yield return (measure.Name, Join(places), group.Key);
        }

        static string Name(int[] numbers, int count)
        {
            if (numbers.Length == count)
            {
                return count is 1 ? "in fold 0" : "in every fold";
            }

            var names = numbers.Take(MostNamedFolds).Select(fold => fold.ToString(CultureInfo.InvariantCulture));
            return (numbers.Length is 1 ? "in fold " : "in folds ")
                + Join([.. numbers.Length > MostNamedFolds ? names.Append("others") : names]);
        }
    }

    private static string Join(string[] items) =>
        items.Length is 1 ? items[0] : $"{string.Join(", ", items[..^1])} and {items[^1]}";

    /// <summary>The scores of one measure, by fold number.</summary>
    private sealed record Measure(string Name, IReadOnlyList<double> Folds, double Mean, double Pooled)
    {
        private readonly MetricScores? _source;

        public Measure(MetricScores source)
            : this(source.Score.Name, [.. source.FoldScores.Select(score => score.Value)], source.MeanFoldScore, source.PooledScore.Value) =>
            _source = source;

        public string PooledReason => Explain(_source?.PooledScore);

        public string Reason(int fold) => Explain(_source?.FoldScores[fold]);

        private static string Explain(ScoreValue? score) => score?.UndefinedReason ?? "The result does not hold the reason.";
    }
}
