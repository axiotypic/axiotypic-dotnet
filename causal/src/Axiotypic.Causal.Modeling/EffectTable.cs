// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Causal.Modeling;

internal static class EffectTable
{
    // The estimators always report both interventions and their paired difference, in that order.
    public static TableBlock Create(ContentOptions options, IReadOnlyList<EffectRow> summary, double? standardError = null)
    {
        var difference = summary[2];
        List<ContentColumn<EffectRow>> columns =
        [
            new("Measure", row => Name(row.Measure)),
            new("Estimate", row => row.Value),
        ];
        if (standardError.HasValue)
        {
            columns.Add(new("Std. error", row => row == difference ? standardError : null));
        }

        List<RichText> notes =
        [
            $"Control sets {difference.Control}. Treatment sets {difference.Treated}.",
            $"{difference.Target}. The difference is treated minus control.",
        ];
        if (difference.Interval == EffectInterval.None)
        {
            notes.Add("No residual degrees of freedom remain to estimate a standard error or interval.");
        }
        else
        {
            columns.Add(new("Lower", row => row.Lower));
            columns.Add(new("Upper", row => row.Upper));
            notes.Add(difference.Interval == EffectInterval.Confidence
                ? "Lower and Upper give the 95% confidence interval for the difference."
                : "Lower and Upper give the central 95% credible interval for the difference. " +
                    "They interpolate between sorted draws (Linear).");
        }

        return new TableBlock(TableBlock.Create(options, summary, [.. columns])) { Notes = [.. notes] };
    }

    private static string Name(EffectMeasure measure) => measure switch
    {
        EffectMeasure.ControlMean => "Control mean",
        EffectMeasure.TreatedMean => "Treated mean",
        EffectMeasure.MeanDifference => "Mean difference",
        EffectMeasure.ControlProbability => "Control probability",
        EffectMeasure.TreatedProbability => "Treated probability",
        EffectMeasure.ProbabilityDifference => "Probability difference",
        _ => throw new ArgumentOutOfRangeException(nameof(measure)),
    };
}
