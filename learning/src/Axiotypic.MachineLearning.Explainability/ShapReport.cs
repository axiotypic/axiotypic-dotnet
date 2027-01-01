// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.MachineLearning.Explainability;

// The calculation and wording that the dense, formula and posterior reports share.
internal static class ShapReport
{
    // The values hold one block of inputs per query row. Every row has equal weight.
    internal static double MeanAbsolute(ReadOnlySpan<double> values, int input, int inputs)
    {
        var queries = values.Length / inputs;
        var total = new CompensatedTotal();
        for (var row = 0; row < queries; row++)
        {
            total.Add(Math.Abs(values[row * inputs + input]));
        }

        return total.DivideBy(queries);
    }

    // The scale keeps its type, because the caller's options can hold a formatter for it.
    internal static RichText Description<TScale>(ContentOptions options, ShapMethod method, TScale scale, int queries, int reference)
        where TScale : struct, Enum =>
        options.Text($"{method} SHAP on the {scale} scale for {queries} query {(queries == 1 ? "row" : "rows")} and {reference} reference {(reference == 1 ? "row" : "rows")}.");

    // A table cell limits its digits and records whether it lost any. A sentence would show every digit.
    internal static (RichText Text, int? RoundedDigits) Number(ContentOptions options, double number)
    {
        var table = TableBlock.Create(options, [number], new ContentColumn<double>("Number", value => value));
        return (table.Rows[0][0], table.RoundedDigits);
    }
}
