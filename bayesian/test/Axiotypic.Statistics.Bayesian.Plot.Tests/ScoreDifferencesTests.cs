// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Drawing;
using Axiotypic.Plot;
using Axiotypic.Plot.Tests;

namespace Axiotypic.Statistics.Bayesian.Plot;

public sealed class ScoreDifferencesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Deliberately out of order. Two units share x and the same pair of scores.
    private static Dictionary<string, double> Predictors => new(StringComparer.Ordinal)
    {
        ["d"] = 4,
        ["b"] = 2,
        ["a"] = 2,
        ["c"] = 8,
    };

    [Fact]
    public void PointsUseThePublicDifferenceInOrderIncludingCoincidentObservations()
    {
        var first = Terms([-2, -2, -3, -4, -2, -2, -3, -4]).Loo(Token);
        var second = Terms([-1, -1, -4, -4, -1, -1, -4, -4]).Loo(Token);
        var forward = ModelComparison.Compare(first, second).ByUnit(Predictors);
        var reverse = ModelComparison.Compare(second, first).ByUnit(Predictors);
        var figure = Draw(forward);
        var reversed = BayesPlots.ScoreDifferences(reverse, "Age (years)", "visit", "second", "first");
        Assert.Equal([2d, 2, 8, 4], forward.Select(row => row.Predictor));
        Assert.Equal([1d, 1, -1, 0], forward.Select(row => row.Pair.ElpdDifference));
        Assert.Equal(forward.Select(row => -row.Pair.ElpdDifference), reverse.Select(row => row.Pair.ElpdDifference));
        Assert.Equal(2, Assert.Single(figure.Panels).Layers.Length);
        Assert.Equal(Normalize(Mark.RuleY(0d).WithKey("equal")), Plain(figure, "equal"));
        Check(figure, "original", forward);
        Check(reversed, "original", reverse);
        var (title, description) = Text(figure);
        Assert.Contains("second minus first", title, StringComparison.Ordinal);
        Assert.Contains("Age (years)", title, StringComparison.Ordinal);
        Assert.Contains("Above zero favors second", description, StringComparison.Ordinal);
        Assert.Contains("nats per visit", description, StringComparison.Ordinal);
        Assert.Contains("Above zero favors first", Text(reversed).Description, StringComparison.Ordinal);
    }

    [Fact]
    public void BothAxesHaveTheDefaultMarginOfPlotAndIncludeZero()
    {
        var first = Terms([-2, -2, -3, -4, -2, -2, -3, -4]).Loo(Token);
        var second = Terms([-1, -1, -1, -3, -1, -1, -1, -3]).Loo(Token);
        var rows = ModelComparison.Compare(first, second).ByUnit(Predictors);
        Assert.Equal([1d, 1, 2, 1], rows.Select(row => row.Pair.ElpdDifference));

        // The ages go from 2 to 8. Every difference is positive, so the smallest value on the vertical axis is zero.
        var figure = Draw(rows);
        Assert.StartsWith("Age (years) from 1.7 to 8.3. ELPD difference (nats per visit) from -0.1 to 2.1.",
            figure.Prepare().Summary, StringComparison.Ordinal);
        AxisClearance.Check(FigureText.Svg(figure), (0, 0));
    }

    [Fact]
    public void NeighboringPredictorsAreClearOfTheAxisLines()
    {
        var score = Terms([-2, -2, -3, -4, -2, -2, -3, -4]).Loo(Token);
        var pairs = ModelComparison.Compare(score, score).ByUnit(Predictors);

        // A twentieth of this range is less than half the gap between two doubles.
        AxisClearance.Check(FigureText.Svg(Draw([(pairs[0].Pair, 1), (pairs[1].Pair, double.BitIncrement(1))])), (0, 0));
    }

    [Fact]
    public void CategoriesKeepTheKeysOfTiedUnitsAndAllowZeroDifferences()
    {
        var score = Terms([-2, -2, -3, -4, -2, -2, -3, -4]).Loo(Token);
        var comparison = ModelComparison.Compare(score, score);
        var labels = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["d"] = "A",
            ["c"] = "B",
            ["a"] = "A",
            ["b"] = "B",
        };
        var rows = comparison.ByUnit(labels);
        var figure = BayesPlots.ScoreDifferencesByCategory(rows, "Process", "batch", "first", "second");
        Assert.Equal(["A", "B", "B", "A"], rows.Select(row => row.Predictor));
        Assert.Contains("Process", Text(figure).Description, StringComparison.Ordinal);
        var expected = Mark.Points(Column.Copy(rows.Select(row => row.Predictor).ToArray()), Column.Copy(new double[4]));
        Assert.Equal(Normalize(expected.WithKey("original")), Plain(figure, "original"));
        Assert.Contains("1 point", Text(Draw([(rows[0].Pair, 5)])).Description, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => BayesPlots.ScoreDifferencesByCategory(
            [(rows[0].Pair, " ")], "Process", "batch", "first", "second"));
    }

    [Fact]
    public void TheCallerSummarizesEachMultirowUnitAndNamesTheSummary()
    {
        var first = Terms([-2, -2, -3, -4, -2, -2, -3, -4]).ByGroup([81, -5, 81, -5]).Waic(Token);
        var second = Terms([-1, -1, -1, -5, -1, -1, -1, -5]).ByGroup([7, 4, 7, 4]).Waic(Token);
        var comparison = ModelComparison.Compare(first, second);
        Assert.Throws<ArgumentException>(() => comparison.ByUnit(Predictors));
        var rows = comparison.ByUnit(Predictors, values => values.Average());
        Assert.Equal([5d, 3], rows.Select(row => row.Predictor));
        Assert.Equal(["a", "c"], rows[0].Pair.RowKeys);
        Assert.Throws<ArgumentException>("summary", () => Draw(rows));
        var figure = BayesPlots.ScoreDifferences(rows, "Age (years)", "participant", "first", "second", "mean over visits");
        Check(figure, "original", rows);
        Assert.Contains("mean over visits", Text(figure).Description, StringComparison.Ordinal);
        Assert.DoesNotContain("Pareto", Text(figure).Description, StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedRefitKeepsTheOriginalWarningAndOnlyACheckedReplacementIsMarked()
    {
        var reference = Terms([-2, -2, -3, -4, -2, -2, -3, -4]).Loo(Token);
        var candidate = Terms([-1, -2, -4, -4, -1, -3, -5, -4]).Loo(Token);
        var options = new NutsOptions(100) { Chains = 2, Warmup = 100, Draws = 100 };
        var limits = new SamplingCheckOptions(maxRHat: 10, minEssPerChain: 0, minEbfmi: 0);
        var report = candidate.RefitFlagged(options, split =>
        {
            if (split.Original.Unit == 1)
            {
                throw new InvalidOperationException("Failed training fit.");
            }

            var model = new Model();
            var law = new Normal(model.Parameter("mu", new Normal(0, 1)), 1);
            return split.Prepare(model, law, law);
        }, checks: limits, cancellationToken: Token);
        Assert.Equal([RefitStatus.Failed, RefitStatus.Succeeded], report.Attempts.Select(attempt => attempt.Status));
        var rows = ModelComparison.Compare(reference, report.Score).ByUnit(Predictors);
        Assert.Equal(candidate.Pointwise[1], rows[1].Pair.Candidate);
        Assert.True(rows[1].Pair.Candidate.HasWarning);
        Assert.True(rows[2].Pair.Candidate.IsExactRefit);
        Assert.Null(rows[2].Pair.Candidate.ParetoK);
        var figure = Draw(rows);
        Check(figure, "original", [rows[0], rows[3]]);
        Check(figure, "warning", [rows[1]]);
        Check(figure, "refit", [rows[2]]);
        var mixed = ModelComparison.Compare(report.Score, candidate).ByUnit(Predictors);
        Check(Draw(mixed), "mixed", [mixed[2]]);
    }

    [Fact]
    public void MissingPairsAndNonfinitePredictorsCannotSilentlyDropUnits()
    {
        var score = Terms([-2, -2, -3, -4, -2, -2, -3, -4]).Loo(Token);
        var rows = ModelComparison.Compare(score, score).ByUnit(Predictors);
        Assert.Throws<ArgumentException>(() => Draw([]));
        Assert.Throws<ArgumentException>(() => Draw([(null!, 1)]));
        Assert.Throws<ArgumentException>(() => Draw([(rows[0].Pair, double.NaN)]));
        Assert.Throws<ArgumentException>(() => Draw([(rows[0].Pair, double.PositiveInfinity)]));
        Assert.Throws<ArgumentException>(() => BayesPlots.ScoreDifferences(rows, " ", "visit", "first", "second"));
    }

    private static PointwiseLogLikelihood Terms(double[] terms)
    {
        var model = new Model();
        model.Parameter("mu", new Normal(0, 1));
        var fit = model.Sample(new NutsOptions(41) { Chains = 1, Warmup = 10, Draws = 2 }, cancellationToken: Token);
        var target = new ObservationTarget("y", ["a", "b", "c", "d"], "measurement", "known age");
        return PointwiseLogLikelihood.FromValues(fit, LikelihoodKind.Density, target,
            new ReadOnlyTensorSpan<double>(terms, [1, 2, 4]), [0, 0, 1, 2]);
    }

    private static Figure Draw(IReadOnlyList<(PairedScore Pair, double Predictor)> rows) =>
        BayesPlots.ScoreDifferences(rows, "Age (years)", "visit", "first", "second");

    private static void Check(Figure figure, string key, IReadOnlyList<(PairedScore Pair, double Predictor)> rows)
    {
        var expected = Mark.Points(Column.Copy(rows.Select(row => row.Predictor).ToArray()),
            Column.Copy(rows.Select(row => row.Pair.ElpdDifference).ToArray()));
        Assert.Equal(Normalize(expected.WithKey(key)), Plain(figure, key));
    }

    private static Layer Plain(Figure figure, string key) =>
        Normalize(Assert.Single(Assert.Single(figure.Panels).Layers, layer => layer.Key == key));

    private static Layer Normalize(Layer layer) => layer.WithTitle("Data").WithColor(new Rgba32(0, 0, 0, 255)).WithOpacity(1);

    private static (string Title, string Description) Text(Figure figure) =>
        (FigureText.Title(figure), FigureText.Description(figure));
}
