// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Hebrew puts an invisible direction mark before a minus sign, and a writer must keep it.</summary>
public sealed class DirectionMarkTests
{
    private static readonly ContentOptions s_hebrew = new() { FormatProvider = CultureInfo.GetCultureInfo("he-IL") };

    [Fact]
    public void ASummaryKeepsTheMarkInANegativeNumberAndEscapesItInAName()
    {
        var row = new ElementSummary("a\u200Eb", -1234.5678, 2.5, -1240, -1230, double.NaN, double.NaN);
        var text = TextContentWriter.Render(new SummaryTable([row], new SummaryOptions()), s_hebrew);

        CheckMarked(-1234.5678, "G6", text);
        CheckMarked(-1240, "G4", text);
        Assert.Contains(@"a\u200Eb", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ARankingKeepsTheMarkInANegativeNumber()
    {
        var target = new ScoringTarget("y", LikelihoodKind.Density, [1, 2], null, null);
        PredictiveScore Score(double elpd) => new(target, PredictiveCriterion.Waic,
            [new PointwiseScore(0, elpd, 0, null, false), new PointwiseScore(1, elpd, 0, null, false)], null);
        var ranking = ModelRanking.Create(new Dictionary<string, PredictiveScore> { ["a"] = Score(-1), ["b"] = Score(-3) });
        var text = TextContentWriter.Render(ranking, s_hebrew);

        CheckMarked(-2, "F2", text);
        CheckMarked(-4, "F2", text);
        Assert.DoesNotContain(@"\u200E", text, StringComparison.Ordinal);
    }

    private static void CheckMarked(double value, string format, string text)
    {
        var expected = value.ToString(format, s_hebrew.FormatProvider);
        Assert.StartsWith("\u200E", expected, StringComparison.Ordinal);
        Assert.Contains($" {expected}", text, StringComparison.Ordinal);
    }
}
