// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Statistics.Regression;

/// <summary>Reports results already calculated by a resampling test. Never runs another fit.</summary>
internal static class ResamplingContent
{
    public static RichContent Describe(ParametricBootstrapTest test, ContentOptions options) =>
        Test(options, options.Text($"Parametric bootstrap. Seed: {test.Seed}."), test.Statistic, test.Extreme,
            test.Replicates.Count, test.Failed, test.LowerBound, test.UpperBound, "Estimated");

    public static RichContent Describe(RegressionPermutationTest test, ContentOptions options)
    {
        var content = Test(options, test.IsExact ? options.Text($"Permutation test. {test.Scheme}. Tried every order.")
            : options.Text($"Permutation test. {test.Scheme}. Drew orders at random. Seed: {test.Seed}."),
            test.Statistic, test.Extreme, test.Permutations, test.Failed, test.LowerBound, test.UpperBound,
            !test.IsExact ? "Estimated" : test.Scheme == PermutationScheme.FreedmanLane ? "Enumerated" : "Exact");
        return test.Scheme == PermutationScheme.FreedmanLane
            ? content.Add(new CalloutBlock(CalloutKind.Note,
                "With nuisance predictors the Freedman-Lane test is generally approximate even when it tries every order."))
            : content;
    }

    private static RichContent Test(ContentOptions options, RichText title, double statistic, int extreme, int count,
        int failed, double lower, double upper, string kind)
    {
        var content = RichContent.Create(new ParagraphBlock(title),
            new ParagraphBlock(options.Text($"Statistic: {statistic}. At least as extreme: {extreme} of {count}.")));
        if (failed > 0)
        {
            return content.Add(new CalloutBlock(CalloutKind.Warning,
                options.Text($"Failed repeats: {failed}. Possible p-values range from {lower} to {upper}.")));
        }

        // Without failures both bounds are the p-value.
        return content.Add(new ParagraphBlock(options.Text($"{kind} p-value: {Probability(lower, options)}.")));
    }

    internal static RichText Probability(double value, ContentOptions options) =>
        value < 0.0001 ? options.Text($"< {0.0001}") : options.Text($"{value}");

    public static RichContent Describe(PairsBootstrap result, ContentOptions options)
    {
        var count = result.Labels.Count;
        var shown = Math.Min(count, options.MaxRows ?? count);
        var table = new TableBlock(TableBlock.Create(options, Enumerable.Range(0, shown),
            new("Term", i => result.Labels[i]), new("Estimate", i => result.Intervals[i].Estimate),
            new("Std. error", i => Available(result.Intervals[i].StandardError)),
            new("Lower", i => Available(result.Intervals[i].Lower)), new("Upper", i => Available(result.Intervals[i].Upper))))
        {
            Title = options.Text($"Pairs bootstrap. Repeats: {result.Replicates.Count}. Seed: {result.Seed}."),
            OmittedRows = shown == count ? null : new OmittedRows(shown, count - shown),
            Notes = count == 0 ? [] : [options.Text($"Method: {result.Intervals[0].Method}. Confidence level: {result.Intervals[0].Level}.")],
        };
        var content = RichContent.Create(table);
        if (result.Failed > 0)
        {
            content = content.Add(new CalloutBlock(CalloutKind.Warning,
                options.Text($"Failed bootstrap refits: {result.Failed}. Standard errors and limits are unavailable.")));
        }

        if (result.FailedJackknife > 0)
        {
            content = content.Add(new CalloutBlock(CalloutKind.Warning,
                options.Text($"Failed delete-one refits: {result.FailedJackknife}. The BCa limits are unavailable.")));
        }

        return content;

        static object Available(double value) => double.IsNaN(value) ? "unavailable" : value;
    }
}
