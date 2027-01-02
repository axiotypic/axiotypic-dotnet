// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;

namespace Axiotypic.MachineLearning;

internal static class SelectionContent
{
    internal static RichContent Plans(ContentOptions options, int best, IReadOnlyList<PlanScores> scores,
        ComparedScore compared, string? primaryName, LabelRule? labels) =>
        Plans(options, labels, best, scores.Count, scores[0].Metrics, primaryName ?? "Score", repeated: false,
            (plan, measure) => measure == 0 ? scores[plan].PooledScore : scores[plan].Metrics[measure].PooledScore.Value,
            compared == ComparedScore.MeanOfFolds ? plan => scores[plan].MeanFoldScore : null,
            scores[0].Thresholds is null ? null : plan => scores[plan].Thresholds!.LabelRule);

    internal static RichContent RepeatedPlans(ContentOptions options, int best, IReadOnlyList<RepeatedPlanScores> scores,
        LabelRule? labels)
    {
        var metrics = scores[0].Repetitions[0].Metrics;
        return Plans(options, labels, best, scores.Count, metrics, metrics[0].Score.Name, repeated: true,
            (plan, measure) => measure == 0 ? scores[plan].MeanPooledScore :
                CrossValidationResult.Mean([.. scores[plan].Repetitions.Select(run => run.Metrics[measure].PooledScore.Value)]),
            metrics[0].Score.Compared == ComparedScore.MeanOfFolds ? plan => scores[plan].MeanFoldScore : null, null);
    }

    private static RichContent Plans(ContentOptions options, LabelRule? labels, int best, int count,
        IReadOnlyList<MetricScores> metrics, string primaryName, bool repeated, Func<int, int, double> pooled,
        Func<int, double>? foldMean, Func<int, LabelRule>? rule)
    {
        ArgumentNullException.ThrowIfNull(options);
        var shown = Math.Min(count, options.MaxRows ?? count);
        // Put the winner first when the limit would otherwise hide it. The remaining indices stay in order.
        IEnumerable<int> rows = Enumerable.Range(0, shown);
        if (best >= shown)
        {
            rows = Enumerable.Range(0, shown - 1).Prepend(best);
        }

        List<ContentColumn<int>> columns = [new("Plan", row => row == best ? options.Text($"{row} (best)") : row)];
        List<RichText> notes =
        [
            "The best score is optimistic because it helped choose the plan.",
            "Plan numbers start at zero.",
        ];
        AddLabels(notes, labels);
        if (rule is not null)
        {
            // Rounding a cutoff or changing the tie rule can change the winner's decisions.
            columns.Add(new("Threshold", row => rule(row).Threshold) { Format = "R" });
            columns.Add(new("Ties", row => rule(row).TieIsPositive ? "Positive" : "Negative"));
        }

        for (var i = 0; i < Math.Max(1, metrics.Count); i++)
        {
            var measure = i;
            var name = i == 0 ? primaryName : metrics[i].Score.Name;
            AddScores(columns, notes, name, count, row => pooled(row, measure), repetitions: false);
        }

        if (foldMean is not null)
        {
            AddScores(columns, notes, "Fold mean", count, foldMean, repetitions: false);
            notes.Add($"The choice used the fold mean of {primaryName}.");
        }

        return RichContent.Create(new TableBlock(TableBlock.Create(options, rows, [.. columns]))
        {
            Title = repeated ? "Plan selection (mean pooled scores across repetitions)" : "Plan selection (pooled scores)",
            Notes = [.. notes],
            OmittedRows = shown < count ? new OmittedRows(shown, count - shown) : null,
            CanDropColumns = true,
        });
    }

    internal static RichContent Repetitions<TModel>(ContentOptions options,
        IReadOnlyList<ValidationRepetition<TModel>> runs, IReadOnlyList<RepeatedFoldSelection>? selections,
        LabelRule? labels)
    {
        ArgumentNullException.ThrowIfNull(options);
        var count = runs.Count;
        var shown = Math.Min(count, options.MaxRows ?? count);
        var rows = Enumerable.Range(0, shown).Append(-1);
        List<ContentColumn<int>> columns = [new("Repetition", row => row < 0 ? "Mean" : row)];
        List<RichText> notes =
        [
            "Repeated predictions for the same row are dependent. Repetitions are not independent observations.",
        ];
        AddLabels(notes, labels);
        if (selections is not null)
        {
            // A split sequence uses the same number of splits in every repetition.
            var splits = runs[0].Splits.Count;
            columns.Add(new("Plans", row => row < 0 ? null : string.Join(", ", Enumerable.Range(row * splits, splits)
                .Select(index => selections[index].BestIndex.ToString(CultureInfo.InvariantCulture)))));
            notes.Add("Plans are zero-based indices in outer split order.");
        }

        for (var i = 0; i < runs[0].Metrics.Count; i++)
        {
            var measure = i;
            var name = runs[0].Metrics[i].Score.Name;
            AddScores(columns, notes, $"{name} pooled", count,
                row => runs[row].Metrics[measure].PooledScore.Value, repetitions: true);
            AddScores(columns, notes, $"{name} fold mean", count,
                row => runs[row].Metrics[measure].MeanFoldScore, repetitions: true);
        }

        return RichContent.Create(new TableBlock(TableBlock.Create(options, rows, [.. columns]))
        {
            Title = selections is null ? "Repeated validation" : "Repeated nested validation",
            Notes = [.. notes],
            OmittedRows = shown < count ? new OmittedRows(shown, count - shown) : null,
            CanDropColumns = true,
        });
    }

    private static void AddLabels(List<RichText> notes, LabelRule? labels)
    {
        if (labels is not null)
        {
            notes.Add(labels.DescribeLabels());
        }
    }

    private static void AddScores(List<ContentColumn<int>> columns, List<RichText> notes, string name,
        int count, Func<int, double> score, bool repetitions)
    {
        // The mean and the warning cover the entire run, including rows beyond the display limit.
        var values = Enumerable.Range(0, count).Select(score).ToArray();
        var mean = repetitions ? CrossValidationResult.Mean(values) : 0;
        columns.Add(new(name, row => row < 0 ? mean : values[row]));
        var undefined = Enumerable.Range(0, count).Where(row => double.IsNaN(values[row])).ToArray();
        if (undefined.Length > 0)
        {
            const int Limit = 10;
            var indices = string.Join(", ", undefined.Take(Limit).Select(row => row.ToString(CultureInfo.InvariantCulture)));
            var more = undefined.Length > Limit ? FormattableString.Invariant($" and {undefined.Length - Limit} more") : "";
            var item = repetitions ? "repetition" : "plan";
            var place = undefined.Length == 1 ? item : item + "s";
            notes.Add($"{name} is undefined for {place} {indices}{more}.");
        }

        if (double.IsNaN(mean))
        {
            notes.Add($"The mean of {name} is undefined.");
        }
    }
}
