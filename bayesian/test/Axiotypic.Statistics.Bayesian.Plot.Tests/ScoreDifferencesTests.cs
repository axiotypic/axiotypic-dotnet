// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using System.Xml.Linq;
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
            figure.Prepare(Token).Summary, StringComparison.Ordinal);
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
        Assert.Equal(Normalize(expected.WithKey("original").WithMarker(MarkerShape.Disc)), Plain(figure, "original"));
        Assert.Contains("1 point", Text(Draw([(rows[0].Pair, 5)])).Description, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => BayesPlots.ScoreDifferencesByCategory(
            [(rows[0].Pair, " ")], "Process", "batch", "first", "second"));
    }

    [Fact]
    public void CategoriesStayAlignedWhenOnlySomeUnitsHaveWarnings()
    {
        var reference = Terms([-2, -2, -3, -4, -2, -2, -3, -4]).Loo(Token);
        var candidate = Terms([-1, -2, -4, -4, -1, -3, -5, -4]).Loo(Token);
        var labels = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["a"] = "A",
            ["b"] = "B",
            ["c"] = "B",
            ["d"] = "A",
        };
        var rows = ModelComparison.Compare(reference, candidate).ByUnit(labels);
        Assert.Equal([false, true, true, false], rows.Select(row => row.Pair.Candidate.HasWarning));

        CheckCategories(rows, ["A", "B"], ("original", "Original score", [0, 3]), ("warning", "Unresolved warning", [1, 2]));
    }

    // Each case lists the rows in order. A repeated row is a tie, because it has the same pair of scores.
    [Theory]
    [InlineData("original:A warning:B")]
    [InlineData("original:A original:B warning:B")]
    [InlineData("original:A warning:B original:B warning:A")]
    [InlineData("refit:B mixed:A refit:A mixed:B")]
    [InlineData("warning:C original:A mixed:B refit:A original:C original:C mixed:B")]
    [InlineData("mixed:D refit:C warning:B original:A")]
    [InlineData("warning:B warning:A warning:B")]
    [InlineData("original:b warning:B original:A warning:a")]
    public void EveryMixtureOfStatusesKeepsTheCategoriesInOrderOfAppearance(string units)
    {
        ArgumentNullException.ThrowIfNull(units);
        var (statuses, rows) = Units(units);
        var parts = units.Split(' ').Select(unit => unit.Split(':')).ToArray();
        var series = statuses
            .Select(status => (status.Key, status.Label, Rows: Enumerable.Range(0, parts.Length).Where(i => parts[i][0] == status.Key).ToArray()))
            .Where(item => item.Rows.Length > 0)
            .ToArray();

        CheckCategories(rows, parts.Select(part => part[1]).Distinct(StringComparer.Ordinal).ToArray(), series);
    }

    [Theory]
    [InlineData("original:A refit:A")]
    [InlineData("original:A warning:A")]
    [InlineData("original:A mixed:A")]
    [InlineData("refit:A warning:A")]
    [InlineData("refit:A")]
    [InlineData("warning:A")]
    [InlineData("mixed:A")]
    public void AStatusKeepsItsMarkerWhenAnotherIsMissing(string units)
    {
        ArgumentNullException.ThrowIfNull(units);
        var all = FigureText.Styles(DrawCategories(Units("original:A refit:A warning:A mixed:A").Rows));
        var some = FigureText.Styles(DrawCategories(Units(units).Rows));
        Assert.All(units.Split(' '), unit => Assert.Contains(some, style => style.StartsWith($"{Fill(unit.Split(':')[0])} marker ", StringComparison.Ordinal)));
        Assert.Subset(all, some);
    }

    // The names are in neither alphabetical order nor its reverse. There are enough of them for the set to grow several times.
    [Fact]
    public void ManyCategoriesKeepTheirOrderOfAppearance()
    {
        var names = Enumerable.Range(0, 60).Select(i => $"c{i * 37 % 60}").ToArray();
        var rows = Units(string.Join(' ', names.Select((name, i) => $"{(i % 3 == 0 ? "warning" : "original")}:{name}"))).Rows;

        // Plot takes the order of a plain column from its values, and refuses layers whose orders differ.
        var plain = Mark.Points(Column.Copy(names), Column.Copy(new double[names.Length])).WithKey("plain");
        AssertPrepares(Figure.Single(DrawCategories(rows).Panels[0].Add(plain)));
    }

    [Theory]
    [InlineData("original:A warning:A warning:B original:B", "original:A original:B")]
    [InlineData("original:A warning:B refit:C", "original:A original:B original:C")]
    [InlineData("warning:C original:A mixed:B original:C", "warning:C warning:A warning:B")]
    public void AFigureWithSeveralStatusesSharesItsAxisWithOneStatus(string units, string others)
    {
        ArgumentNullException.ThrowIfNull(units);
        ArgumentNullException.ThrowIfNull(others);
        var several = DrawCategories(Units(units).Rows).Panels[0];
        var one = DrawCategories(Units(others).Rows).Panels[0];

        AssertPrepares(Figure.Grid(2, 1, several, one).WithSharedX());
        AssertPrepares(Figure.Grid(2, 1, one, several).WithSharedX());
    }

    [Theory]
    [InlineData("original:A warning:A warning:B original:B")]
    [InlineData("original:A warning:B refit:C")]
    [InlineData("warning:C original:A mixed:B original:C")]
    public void AFigureWithSeveralStatusesTakesAPlainLayerOfItsCategories(string units)
    {
        ArgumentNullException.ThrowIfNull(units);
        var rows = Units(units).Rows;
        var categories = rows.Select(row => row.Predictor).Distinct(StringComparer.Ordinal).ToArray();
        var plain = Mark.Points(Column.Copy(categories), Column.Copy(new double[categories.Length])).WithKey("plain");

        AssertPrepares(Figure.Single(DrawCategories(rows).Panels[0].Add(plain)));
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
        var (score, candidate) = PartlyRefitted();
        var rows = ModelComparison.Compare(reference, score).ByUnit(Predictors);
        Assert.Equal(candidate.Pointwise[1], rows[1].Pair.Candidate);
        Assert.True(rows[1].Pair.Candidate.HasWarning);
        Assert.True(rows[2].Pair.Candidate.IsExactRefit);
        Assert.Null(rows[2].Pair.Candidate.ParetoK);
        var figure = Draw(rows);
        Check(figure, "original", [rows[0], rows[3]]);
        Check(figure, "warning", [rows[1]]);
        Check(figure, "refit", [rows[2]]);
        var mixed = ModelComparison.Compare(score, candidate).ByUnit(Predictors);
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

    /// <summary>Makes a row for each status and category, such as "warning:A". Rows with one status have the same scores.</summary>
    private static ((string Key, string Label, PairedScore Pair)[] Statuses, (PairedScore Pair, string Predictor)[] Rows) Units(string units)
    {
        var (score, original) = PartlyRefitted();
        var baseline = Terms([-2, -2, -3, -4, -2, -2, -3, -4]).Loo(Token);
        var pairs = ModelComparison.Compare(baseline, score).ByUnit(Predictors);
        var mixed = ModelComparison.Compare(score, original).ByUnit(Predictors);
        (string Key, string Label, PairedScore Pair)[] statuses =
        [
            ("original", "Original score", pairs[0].Pair),
            ("refit", "Exact refit", pairs[2].Pair),
            ("warning", "Unresolved warning", pairs[1].Pair),
            ("mixed", "Refit and warning", mixed[2].Pair),
        ];
        var rows = units.Split(' ').Select(unit => unit.Split(':')).Select(part => (statuses.Single(status => status.Key == part[0]).Pair, part[1])).ToArray();
        return (statuses, rows);
    }

    // Units b and c have warnings. The refit of b fails, and the refit of c succeeds.
    private static (PredictiveScore Score, PredictiveScore Original) PartlyRefitted()
    {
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
        return (report.Score, candidate);
    }

    /// <summary>Checks the series, their legend and the place of every point in the SVG.</summary>
    /// <param name="rows">The rows to plot.</param>
    /// <param name="categories">The categories from left to right.</param>
    /// <param name="series">The key and legend label of each series, and the positions of its rows.</param>
    private static void CheckCategories(IReadOnlyList<(PairedScore Pair, string Predictor)> rows, string[] categories,
        params (string Key, string Label, int[] Rows)[] series)
    {
        var figure = DrawCategories(rows);
        AssertPrepares(figure);
        Assert.Equal(["equal", .. series.Select(item => item.Key)], Assert.Single(figure.Panels).Layers.Select(layer => layer.Key));

        // The description lists the text of the figure: the axis titles, the categories, the vertical ticks and the legend.
        var root = XDocument.Parse(FigureText.Svg(figure)).Root!;
        var text = FigureText.Description(figure).Split('\n');
        var first = Array.IndexOf(text, "ELPD difference (nats per batch)") + 1;
        Assert.Equal(categories, text[first..(first + categories.Length)]);
        Assert.Equal(series.Select(item => item.Label), text[^series.Length..]);

        // After the background come the axis lines with their ticks, the rule at zero and one group of points per series.
        var paths = root.Elements(root.Name.Namespace + "path").Select(path => Points((string)path.Attribute("d")!)).ToArray();
        var bottom = paths[1][1].Y;
        double[] ticks = [.. paths[1].Skip(3).Chunk(2).Where(tick => tick[0].Y == bottom && tick[1].Y > bottom).Select(tick => tick[0].X)];
        Assert.Equal(categories.Length, ticks.Length);
        var zero = paths[2][0].Y;
        Assert.Equal(zero, paths[2][1].Y);
        var groups = root.Elements(root.Name.Namespace + "g").Where(group => group.Attribute("transform") is null).ToArray();
        Assert.True(groups.Length >= series.Length);
        var drawn = new (double X, double Y)[rows.Count];
        for (var i = 0; i < series.Length; i++)
        {
            var points = groups[i].Elements().Select(use => ((double)use.Attribute("x")!, (double)use.Attribute("y")!)).ToArray();
            Assert.Equal(series[i].Rows.Length, points.Length);
            Assert.Equal(Fill(series[i].Key), (string?)groups[i].Attribute("fill"));
            foreach (var (row, point) in series[i].Rows.Zip(points))
            {
                drawn[row] = point;
            }
        }

        Assert.Equal(rows.Select(row => ticks[Array.IndexOf(categories, row.Predictor)]), drawn.Select(point => point.X));

        // One scale places every difference. The SVG rounds each coordinate to a thousandth.
        var differences = rows.Select(row => row.Pair.ElpdDifference).ToArray();
        var far = Array.IndexOf(differences, differences.MaxBy(Math.Abs));
        var scale = (zero - drawn[far].Y) / differences[far];
        Assert.True(scale > 10);
        Assert.All(differences.Zip(drawn), item => Assert.Equal(item.First * scale, zero - item.Second.Y, 0.005));

        static (double X, double Y)[] Points(string path) =>
        [
            .. path.Split(['M', 'L', 'Z'], StringSplitOptions.RemoveEmptyEntries).Select(point => point.Split(' ')).Select(pair =>
                (double.Parse(pair[0], CultureInfo.InvariantCulture), double.Parse(pair[1], CultureInfo.InvariantCulture))),
        ];
    }

    private static string Fill(string key) => key switch
    {
        "original" => "#1e3656",
        "refit" => "#08797e",
        "warning" => "#bb4318",
        _ => "#7a4091",
    };

    private static PointwiseLogLikelihood Terms(double[] terms)
    {
        var model = new Model();
        model.Parameter("mu", new Normal(0, 1));
        var fit = model.Sample(new NutsOptions(41) { Chains = 1, Warmup = 10, Draws = 2 }, cancellationToken: Token);
        var target = new ObservationTarget("y", ["a", "b", "c", "d"], "measurement", "known age");
        return PointwiseLogLikelihood.FromValues(fit, LikelihoodKind.Density, target,
            new ReadOnlyTensorSpan<double>(terms, [1, 2, 4]), [0, 0, 1, 2]);
    }

    private static void AssertPrepares(Figure figure) =>
        Assert.True(figure.TryPrepare(out _, out var faults), string.Join('\n', faults.Select(item => $"{item.Code}: {item.Message}")));

    private static Figure DrawCategories(IReadOnlyList<(PairedScore Pair, string Predictor)> rows) =>
        BayesPlots.ScoreDifferencesByCategory(rows, "Process", "batch", "first", "second");

    private static Figure Draw(IReadOnlyList<(PairedScore Pair, double Predictor)> rows) =>
        BayesPlots.ScoreDifferences(rows, "Age (years)", "visit", "first", "second");

    private static void Check(Figure figure, string key, IReadOnlyList<(PairedScore Pair, double Predictor)> rows)
    {
        var expected = Mark.Points(Column.Copy(rows.Select(row => row.Predictor).ToArray()),
            Column.Copy(rows.Select(row => row.Pair.ElpdDifference).ToArray()));
        var marker = key switch
        {
            "original" => MarkerShape.Disc,
            "refit" => MarkerShape.Square,
            "warning" => MarkerShape.Triangle,
            _ => MarkerShape.Diamond,
        };
        Assert.Equal(Normalize(expected.WithKey(key).WithMarker(marker)), Plain(figure, key));
    }

    private static Layer Plain(Figure figure, string key) =>
        Normalize(Assert.Single(Assert.Single(figure.Panels).Layers, layer => layer.Key == key));

    private static Layer Normalize(Layer layer) => layer.WithTitle("Data").WithColor(new Rgba32(0, 0, 0, 255)).WithOpacity(1);

    private static (string Title, string Description) Text(Figure figure) =>
        (FigureText.Title(figure), FigureText.Description(figure));
}
