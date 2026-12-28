// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Learning.Explainability;

/// <summary>Describes an explanation as a table with a row for each input.</summary>
internal static class ShapContent
{
    public static RichContent Describe(ShapResult result, ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var means = MeanAbsoluteValues(result);

        // OrderByDescending keeps the order of the inputs when two means are equal.
        var shown = Math.Min(means.Length, options.MaxRows ?? means.Length);
        var table = TableBlock.Create(
            options,
            Enumerable.Range(0, means.Length).OrderByDescending(input => means[input]).Take(shown),
            new("Input", input => input) { Alignment = CellAlignment.Start },
            new("Mean absolute SHAP value", input => means[input]) { Alignment = CellAlignment.End });

        // A cell follows the same rule for digits as the table, and says whether it lost any. A sentence would show them all.
        var baseValue = TableBlock.Create(options, [result.BaseValue], new ContentColumn<double>("Base value", value => value));
        return RichContent.Create(new TableBlock(table)
        {
            Title = "Mean absolute SHAP values",
            Notes = [.. Notes(result, baseValue.Rows[0][0], options)],
            RoundedDigits = table.RoundedDigits ?? baseValue.RoundedDigits,
            Omitted = shown == means.Length ? null : new OmittedRows(shown, means.Length - shown),
        });
    }

    private static double[] MeanAbsoluteValues(ShapResult result)
    {
        var totals = new CompensatedTotal[result.InputCount];
        var rows = result.Predictions.Length;
        for (var row = 0; row < rows; row++)
        {
            var values = result.GetValues(row);
            for (var input = 0; input < totals.Length; input++)
            {
                totals[input].Add(Math.Abs(values[input]));
            }
        }

        return Array.ConvertAll(totals, total => total.DivideBy(rows));
    }

    private static IEnumerable<RichText> Notes(ShapResult result, RichText baseValue, ContentOptions options)
    {
        yield return result.Method switch
        {
            ShapMethod.Exact => "Method: exact, from every subset of the inputs.",
            ShapMethod.Linear => "Method: linear, which gives exact values from the fitted slopes.",
            ShapMethod.Tree => "Method: tree, which gives exact values from the fitted trees.",
            _ => options.Text(
                $"Method: permutation, from {result.PairCount:N0} {(result.PairCount is 1 ? "pair" : "pairs")} of sampled orders for each row, with seed {result.Seed}."),
        };
        if (result.Method is ShapMethod.Permutation)
        {
            // The mean of |v + e| is at least |v| for any error e with mean zero, by Jensen's inequality.
            yield return "The values have random error from the sampling, which tends to make a mean absolute value too large.";
        }

        var rows = result.Predictions.Length;
        yield return options.Text(
            $"{rows:N0} {(rows is 1 ? "row" : "rows")} explained, against {result.ReferenceCount:N0} reference {(result.ReferenceCount is 1 ? "row" : "rows")}.");
        yield return result.Output switch
        {
            ShapOutput.Probability => options.Text($"The values are on the scale of the probability of label {result.PositiveLabel}."),
            ShapOutput.LogOdds => options.Text($"The values are on the scale of the log odds of label {result.PositiveLabel}."),
            _ => "The values are on the scale of the prediction.",
        };
        yield return options.Text($"Base value: {baseValue}. It is the mean prediction for the reference rows, on the same scale.");
        yield return HasGroups(result)
            ? "Inputs are groups of columns, numbered from 0 in the order of the groups."
            : "Inputs are numbered from 0, in the order of the columns.";
    }

    private static bool HasGroups(ShapResult result)
    {
        for (var input = 0; input < result.InputCount; input++)
        {
            if (result.GetColumns(input) is not [var column] || column != input)
            {
                return true;
            }
        }

        return false;
    }
}
