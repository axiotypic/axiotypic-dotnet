// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Plot;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian.Plot;

public sealed class BayesPlotsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void RankDrawsThePublicBandAndEveryChainOfEachQuantity()
    {
        var (_, fit) = Fit();
        var band = RankBand.Create(fit.Chains, fit.Draws, new Philox(97), pointCount: 10,
            iterations: 500, cancellationToken: Token);
        var figure = BayesPlots.Rank(fit.Quantities, band, 5);
        var rng = new Philox(5UL);
        var lines = new List<(double[], double[])>();
        foreach (var quantity in fit.Quantities)
        {
            var ranks = band.Compare(quantity.Draws(), rng);
            for (var i = 0; i < fit.Chains; i++)
            {
                lines.Add((band.Points.ToArray(), ranks.GetCurve(i).ToArray()));
            }
        }

        Check(figure, "chains", Lines(lines));
        Check(figure, "limits", Lines([(band.Points.ToArray(), band.Lower.ToArray()),
            (band.Points.ToArray(), band.Upper.ToArray())]));
        var wrongShape = RankBand.Create(fit.Draws, fit.Chains, new Philox(1), iterations: 500, cancellationToken: Token);
        Assert.Throws<ArgumentException>(() => BayesPlots.Rank(fit.Quantities, wrongShape));
    }

    [Fact]
    public void RankNeedsTwoChains()
    {
        var (model, _) = Fit();
        var fit = model.Sample(new NutsOptions(5) { Chains = 1, Warmup = 20, Draws = 20 }, cancellationToken: Token);
        foreach (var quantities in new[] { fit.Quantities, model.SamplePrior(20, 5, Token).Quantities })
        {
            var error = Assert.Throws<ArgumentException>("quantities", () => BayesPlots.Rank(quantities));
            Assert.Contains("two chains", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void RankRejectsImportanceSelectionIncludingPredictionsFromThoseDraws()
    {
        var (model, fit) = Fit();
        var weighted = fit.Reweight(draw => -Math.Abs(draw["mu"]), cancellationToken: Token);
        var selected = weighted.Resample(17, Token);
        var predictions = model.CheckPredictions(selected, "y", 11, cancellationToken: Token);
        var error = Assert.Throws<ArgumentException>(() => BayesPlots.Rank([fit.Quantities[0], selected.Quantities[0]]));
        Assert.Contains("time order", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => BayesPlots.Rank(predictions.Simulations.Quantities));
        var check = model.CheckPredictions(weighted, "y", 11, cancellationToken: Token);
        Assert.Throws<ArgumentException>(() => BayesPlots.Densities(check));
    }

    [Fact]
    public void ForestUsesTheSelectedSummaryIncludingTheOrderAndRepeatedNames()
    {
        var (_, fit) = Fit();
        ElementDraws[] items = [fit.Quantities[1], fit.Quantities[0], fit.Quantities[1]];
        var options = new SummaryOptions(0.8, SummaryInterval.Shortest);
        var table = items.Summary(options, Token);
        var figure = BayesPlots.Forest(items, options);
        string[] names = ["1. twice", "2. mu", "3. twice"];
        Check(figure, "estimates", Mark.Points(Column.Copy(table.Select(row => row.Mean).ToArray()), Column.Copy(names)));
        Check(figure, "intervals", Mark.Line(Column.Copy<double>([
            table[0].Lower, table[0].Upper, double.NaN, table[1].Lower, table[1].Upper, double.NaN,
            table[2].Lower, table[2].Upper]),
            Column.Copy<string>([names[0], names[0], names[1], names[1], names[1], names[2], names[2], names[2]])));
        Assert.Throws<ArgumentException>(() => BayesPlots.Forest([]));
    }

    [Theory]
    [InlineData(0.00001, "0.001%")]
    [InlineData(0.07, "7%")]
    [InlineData(0.5, "50%")]
    [InlineData(0.9, "90%")]
    [InlineData(0.95, "95%")]
    [InlineData(0.12345678, "12.345678%")]
    [InlineData(0.975, "97.5%")]
    [InlineData(0.99999, "99.999%")]
    [InlineData(0.9999999999999999, "99.99999999999999%")]
    public void ForestNamesTheRequestedLevelAsTheTableDoes(double level, string expected)
    {
        var (_, fit) = Fit();
        foreach (var (interval, kind) in new[] { (SummaryInterval.Central, "central"), (SummaryInterval.Shortest, "shortest") })
        {
            var options = new SummaryOptions(level, interval);
            var table = fit.Quantities.Summary(options, Token);
            var figure = BayesPlots.Forest(fit.Quantities, options);
            var rule = interval == SummaryInterval.Central ? " Limits interpolate between sorted draws (Linear)." : "";
            Assert.EndsWith($"Each line spans the {kind} {expected} credible interval.{rule}",
                FigureText.Description(figure).Split('\n')[0], StringComparison.Ordinal);
            Assert.StartsWith($"{expected} {kind} interval", table.ToString(), StringComparison.Ordinal);
            Check(figure, "intervals", Mark.Line(
                Column.Copy<double>([table[0].Lower, table[0].Upper, double.NaN, table[1].Lower, table[1].Upper]),
                Column.Copy<string>(["mu", "mu", "twice", "twice", "twice"])));
        }
    }

    [Fact]
    public void ForestUsesAndNamesTheQuantileRuleOfEachKindOfDraws()
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var plain = model.SamplePrior(4, 8, Token);
        var weighted = plain.Reweight(draw => draw.Draw == 0 ? double.NegativeInfinity : 0, smooth: false, cancellationToken: Token);
        var options = new SummaryOptions(0.5);

        // Of four sorted draws, interpolation reads positions 1.75 and 3.25. With equal weights on the last three draws and
        // none on the first, the cumulative weight reaches 25% at the lowest of the three and 75% at the highest.
        var all = plain["x"].Draws().Order().ToArray();
        var kept = plain["x"].Draws().Skip(1).Order().ToArray();
        double[] linear = [all[0] + (0.75 * (all[1] - all[0])), all[2] + (0.25 * (all[3] - all[2]))];
        double[] inverted = [kept[0], kept[2]];
        Assert.NotEqual(all[0], linear[0], 1e-3);
        CheckLimits(plain.Quantities, linear);
        CheckLimits(weighted.Quantities, inverted);

        Assert.EndsWith("the central 50% credible interval. Limits interpolate between sorted draws (Linear).",
            Describe(plain.Quantities, options), StringComparison.Ordinal);
        Assert.EndsWith("the central 50% credible interval. Each limit is the first draw where the cumulative weight reaches " +
            "the percentile (InvertedCdf).", Describe(weighted.Quantities, options), StringComparison.Ordinal);

        // The labels are 1. x and 2. x in either order, so the description says which one has weights.
        Assert.Contains("(Linear). In row 2, counting from 1, each limit is instead the first draw",
            Describe([plain.Quantities[0], weighted.Quantities[0]], options), StringComparison.Ordinal);
        Assert.Contains("(Linear). In row 1, counting from 1, each limit is instead the first draw",
            Describe([weighted.Quantities[0], plain.Quantities[0]], options), StringComparison.Ordinal);
        Assert.EndsWith("the shortest 50% credible interval.",
            Describe(weighted.Quantities, new SummaryOptions(0.5, SummaryInterval.Shortest)), StringComparison.Ordinal);

        void CheckLimits(IReadOnlyList<ElementDraws> quantities, double[] expected)
        {
            var row = Assert.Single(quantities.Summary(options, Token));
            Assert.Equal(expected[0], row.Lower, 1e-12);
            Assert.Equal(expected[1], row.Upper, 1e-12);
            Check(BayesPlots.Forest(quantities, options), "intervals",
                Mark.Line(Column.Copy<double>([row.Lower, row.Upper]), Column.Copy<string>(["x", "x"])));
        }

        static string Describe(IEnumerable<ElementDraws> quantities, SummaryOptions options) =>
            FigureText.Description(BayesPlots.Forest(quantities, options)).Split('\n')[0];
    }

    [Theory]
    [InlineData(SummaryInterval.Central, "central")]
    [InlineData(SummaryInterval.Shortest, "shortest")]
    public void ForestNamesTheRequestedLevelWhenTiedDrawsCoverMore(SummaryInterval interval, string kind)
    {
        var model = new Model();
        model.Observe("y", new Poisson(model.Parameter("rate", new Gamma(1, 4))), Response.Poisson([0]));
        var fit = model.Sample(new NutsOptions(3) { Chains = 2, Warmup = 100, Draws = 50 }, cancellationToken: Token);
        var counts = model.CheckPredictions(fit, "y", 19, cancellationToken: Token).Simulations.Quantities;
        var options = new SummaryOptions(0.5, interval);
        var row = Assert.Single(counts.Summary(options, Token));
        var covered = Assert.Single(counts).Draws().Count(value => value >= row.Lower && value <= row.Upper);
        Assert.InRange(covered, 60, 100);
        Assert.Contains($"the {kind} 50% credible interval.", FigureText.Description(BayesPlots.Forest(counts, options)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0.00001, "0.001%")]
    [InlineData(0.95, "95%")]
    [InlineData(0.99999, "99.999%")]
    public void RankNamesTheRequestedLevelOfTheBand(double level, string expected)
    {
        var (_, fit) = Fit();
        var band = RankBand.Create(fit.Chains, fit.Draws, new Philox(97), level, pointCount: 10, iterations: 500, cancellationToken: Token);
        Assert.Contains($"curves leave the {expected} band", FigureText.Description(BayesPlots.Rank(fit.Quantities, band, 5)), StringComparison.Ordinal);
    }

    [Fact]
    public void TheLevelDoesNotFollowTheCurrentCulture()
    {
        var (_, fit) = Fit();
        var band = RankBand.Create(fit.Chains, fit.Draws, new Philox(97), 0.975, pointCount: 10, iterations: 500, cancellationToken: Token);
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("") { NumberFormat = new NumberFormatInfo { NumberDecimalSeparator = "," } };
            Assert.Contains("central 97.5% credible", FigureText.Description(BayesPlots.Forest(fit.Quantities, new SummaryOptions(0.975))),
                StringComparison.Ordinal);
            Assert.Contains("the 97.5% band", FigureText.Description(BayesPlots.Rank(fit.Quantities, band, 5)), StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [Fact]
    public void CompareKeepsTheRankingAndSignedDifferencesWithPairedErrors()
    {
        var ranking = ModelRanking.Create(new Dictionary<string, PredictiveScore>(StringComparer.Ordinal)
        {
            ["wide"] = Score(4),
            ["narrow"] = Score(1),
        });
        var figure = BayesPlots.Compare(ranking);
        var best = ranking.Models[0];
        var next = ranking.Models[1];
        var difference = next.Comparison.ElpdDifference;
        var error = next.Comparison.StandardError;
        Assert.True(difference < 0 && error > 0);
        Check(figure, "estimates", Mark.Points(Column.Copy<double>([0, difference]),
            Column.Copy<string>([best.Name, next.Name])));
        Check(figure, "intervals", Mark.Line(Column.Copy<double>([0, 0, double.NaN, difference - error, difference + error]),
            Column.Copy<string>([best.Name, best.Name, next.Name, next.Name, next.Name])));

        static PredictiveScore Score(double noise)
        {
            var (model, fit) = Fit(noise);
            return model.LogLikelihood(fit, "y", Token).Waic(Token);
        }
    }

    [Fact]
    public void CompareOmitsTheLineWhenOneObservationHasNoPairedError()
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        model.Observe("y", new Normal(mu, 1), [0.1]);
        var fit = model.Sample(new NutsOptions(31) { Chains = 2, Warmup = 40, Draws = 50 }, cancellationToken: Token);
        var score = model.LogLikelihood(fit, "y", Token).Waic(Token);
        var ranking = ModelRanking.Create([new KeyValuePair<string, PredictiveScore>("only", score)]);
        var figure = BayesPlots.Compare(ranking);
        Assert.True(double.IsNaN(ranking.Models[0].Comparison.StandardError));
        Assert.Single(Assert.Single(figure.Panels).Layers);
        Check(figure, "estimates", Mark.Points(Column.Copy<double>([0]), Column.Copy<string>(["only"])));
    }

    // Each case lists the models in rank order. The lines of "over" and "beyond" end below the smallest double. The best
    // model is always level with itself, so the second is the first whose line can overflow.
    [Theory]
    [InlineData("best over")]
    [InlineData("best over far")]
    [InlineData("best near over")]
    [InlineData("best near over far")]
    [InlineData("best over beyond far")]
    [InlineData("best near over beyond")]
    public void CompareKeepsEveryModelInRankOrderWhenALineOverflows(string names)
    {
        ArgumentNullException.ThrowIfNull(names);
        var models = names.Split(' ');
        var ranking = Ranking(models);
        Assert.Equal(models, ranking.Models.Select(model => model.Name));
        var figure = BayesPlots.Compare(ranking);

        // For two units with score differences a and b, the total is a + b and its paired error is |a - b|.
        var expected = models.Select<string, (double Difference, double Error)>(name => name switch
        {
            "best" => (0, 0),
            "near" => (-1, 3),
            "over" => (-1.7e308, double.NaN),
            "beyond" => (-1.71e308, double.NaN),
            _ => (-1.72e308, 0),
        }).ToArray();
        Check(figure, "estimates", Mark.Points(Column.Copy(expected.Select(item => item.Difference).ToArray()), Column.Copy(models)));
        var x = new List<double>();
        var y = new List<string>();
        foreach (var (name, (difference, error)) in models.Zip(expected).Where(item => !double.IsNaN(item.Second.Error)))
        {
            if (x.Count > 0)
            {
                x.Add(double.NaN);
                y.Add(name);
            }

            x.AddRange([difference - error, difference + error]);
            y.AddRange([name, name]);
        }

        Check(figure, "intervals", Mark.Line(Column.Copy(x.ToArray()),
            Column.FromSeries(new Series<string>(y.ToArray()).WithCategories(CategorySet.Create<string>(models)))));

        // The description lists the categories in order, as the drawn axis does.
        var text = FigureText.Description(figure).Split('\n');
        Assert.Equal(models, text.Where(models.Contains));
    }

    [Theory]
    [InlineData("best over far")]
    [InlineData("best near over")]
    public void CompareSharesItsAxisWithPlainCategoriesWhenALineOverflows(string names)
    {
        ArgumentNullException.ThrowIfNull(names);
        var models = names.Split(' ');
        var panel = BayesPlots.Compare(Ranking(models)).Panels[0];
        var plain = Mark.Points(Column.Copy(new double[models.Length]), Column.Copy(models)).WithKey("plain");
        var other = Panel.Create(plain).WithX(Axis.Linear()).WithY(Axis.Category().Reverse());

        AssertPrepares(Figure.Single(panel.Add(plain)));
        AssertPrepares(Figure.Grid(1, 2, panel, other).WithSharedY());
        AssertPrepares(Figure.Grid(1, 2, other, panel).WithSharedY());

        static void AssertPrepares(Figure figure) => Assert.True(figure.TryPrepare(out _, out var faults),
            string.Join('\n', faults.Select(item => $"{item.Code}: {item.Message}")));
    }

    [Fact]
    public void DensitiesUseWholeSimulationsFromBothChainsAndTheObservedSample()
    {
        var (model, fit) = Fit();
        var check = model.CheckPredictions(fit, "y", 19, cancellationToken: Token);
        var options = new KernelDensityOptions { PointCount = 32, Bandwidth = 0.5 };
        var figure = BayesPlots.Densities(check, 3, options);
        var observed = KernelDensity.Estimate<double>(check.Observed, options);
        Check(figure, "observed", Mark.Line(Column.Copy(observed.Points.Span), Column.Copy(observed.Heights.Span)));
        Check(figure, "simulated", Lines([Curve(0, 0), Curve(1, 0), Curve(0, 1)]));

        (double[], double[]) Curve(int chain, int draw)
        {
            var row = check.Simulations.GetDraw(chain, draw);
            var data = Enumerable.Range(0, check.Observed.Length).Select(i => row["y", i]).ToArray();
            var density = KernelDensity.Estimate<double>(data, options);
            return (density.Points.ToArray(), density.Heights.ToArray());
        }
    }

    // A small rate gives many simulated data sets of zeros alone. The estimator has no bandwidth for them.
    [Fact]
    public void DensitiesCountTheDataSetsWithoutACurve()
    {
        var model = new Model();
        model.Observe("y", new Poisson(model.Parameter("rate", new Gamma(1, 4))), Response.Poisson([0, 0, 1, 0, 0, 0]));
        var fit = model.Sample(new NutsOptions(3) { Chains = 2, Warmup = 100, Draws = 50 }, cancellationToken: Token);
        var check = model.CheckPredictions(fit, "y", 19, cancellationToken: Token);
        var constant = Enumerable.Range(0, 50).Count(i =>
        {
            var row = check.Simulations.GetDraw(i % 2, i / 2);
            return Enumerable.Range(1, 5).All(j => row["y", j] == row["y", 0]);
        });
        Assert.InRange(constant, 2, 48);
        var text = FigureText.Description(BayesPlots.Densities(check));
        Assert.Contains($"There are {50 - constant} thin curves,", text, StringComparison.Ordinal);
        Assert.Contains($"Another {constant} simulated data sets had equal values and no curve.", text, StringComparison.Ordinal);

        var smooth = FigureText.Description(BayesPlots.Densities(check, options: new KernelDensityOptions { Bandwidth = 0.5 }));
        Assert.Contains("There are 50 thin curves,", smooth, StringComparison.Ordinal);
        Assert.DoesNotContain("no curve", smooth, StringComparison.Ordinal);

        var flat = new Model();
        flat.Observe("y", new Poisson(flat.Parameter("rate", new Gamma(1, 1e9))), Response.Poisson([0, 0]));
        var zeros = flat.SamplePrior(40, 5, Token);
        var none = FigureText.Description(BayesPlots.Densities(flat.CheckPredictions(zeros, "y", 19, cancellationToken: Token)));
        Assert.StartsWith("The 2 observed values of y are equal and have no curve. 40 simulated data sets had equal values and no curve.",
            none, StringComparison.Ordinal);
    }

    [Fact]
    public void ObservedValuesThatAreEqualHaveNoCurve()
    {
        var model = new Model();
        model.Observe("y", new Normal(model.Parameter("mu", new Normal(0, 1)), 1), [0.5, 0.5, 0.5]);
        var fit = model.Sample(new NutsOptions(3) { Chains = 2, Warmup = 50, Draws = 20 }, cancellationToken: Token);
        var check = model.CheckPredictions(fit, "y", 19, cancellationToken: Token);
        var text = FigureText.Description(BayesPlots.Densities(check, 1));
        Assert.Contains("The 3 observed values of y are equal and have no curve.", text, StringComparison.Ordinal);
        Assert.Contains("There is 1 thin curve,", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ALeaveOneOutUnitCannotHaveTwoValues()
    {
        LooPitValue[] rows = [new(1, 0.2, 0, false), new(3, 0.4, 0.9, true), new(1, 0.7, 0, false)];
        var error = Assert.Throws<ArgumentException>("values", () => BayesPlots.Pit(rows, 40, 97));
        Assert.Contains("Unit 1 has more than one PIT value", error.Message, StringComparison.Ordinal);
        Assert.Contains("flagged 1 Pareto k warning.", FigureText.Description(BayesPlots.Pit(rows[..2], 40, 97)), StringComparison.Ordinal);
    }

    [Fact]
    public void LeaveOneOutPitRefusesValuesThatTheCheckCannotUse()
    {
        LooPitValue[] rows = [new(1, 0.2, 0, false), new(3, 0.4, 0, false)];
        Assert.Throws<ArgumentException>("values", () => BayesPlots.Pit([], 40, 97));
        Assert.Throws<ArgumentException>("uniforms", () => BayesPlots.Pit(rows, 40, [0.5]));
        Assert.Throws<ArgumentOutOfRangeException>("draws", () => BayesPlots.Pit(rows, 0, 97));
        Assert.Throws<ArgumentOutOfRangeException>("values", () => BayesPlots.Pit([new(1, 1.2, 0, false)], 40, 97));
        Assert.Throws<ArgumentOutOfRangeException>("uniforms", () => BayesPlots.Pit(rows, 40, [0.5, 1.5]));
    }

    [Fact]
    public void PredictiveFiguresNeedSimulationsAndUsableDensityOptions()
    {
        var (model, fit) = Fit();
        var reduced = model.CheckStatistics(fit, "y", 19, values => values[0], cancellationToken: Token).Check;
        Assert.Throws<InvalidOperationException>(() => BayesPlots.Densities(reduced));
        Assert.Throws<InvalidOperationException>(() => BayesPlots.Pit(reduced, 23));

        var check = model.CheckPredictions(fit, "y", 19, cancellationToken: Token);
        Assert.Throws<ArgumentOutOfRangeException>("count", () => BayesPlots.Densities(check, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BayesPlots.Densities(check, options: new KernelDensityOptions { Bandwidth = 0 }));
        Assert.ThrowsAny<ArgumentException>(() =>
            BayesPlots.Densities(check, options: new KernelDensityOptions { Lower = 1e6 }));
    }

    [Fact]
    public void PitMarksTheOriginalValuesOfTheLeadingObservations()
    {
        var (model, fit) = Fit();
        var check = model.CheckPredictions(fit, "y", 19, cancellationToken: Token);
        var values = check.Pit(23, Token);
        var report = check.CheckCalibration(23, cancellationToken: Token);
        var marked = report.LeadingObservations.Select(item => values[item.Position]).ToArray();
        CheckPit(BayesPlots.Pit(check, 23), values.ToArray(), marked);
    }

    [Fact]
    public void LeaveOneOutPitKeepsTiesAndEndpointsAndUsesUnitNumbers()
    {
        LooPitValue[] rows = [new(81, 1, 0.9, true), new(21, 0.2, 0, false), new(77, 0, 0, false),
            new(36, 0.2, 0, false), new(2, 0.7, 0, false)];
        double[] uniforms = [0.7, 0.2, 0.9, 0.1, 0.5];
        var values = rows.Select(row => row.Value).ToArray();
        CheckPit(BayesPlots.Pit(rows, 40, uniforms), values, Marks(rows.CheckCalibration(40, uniforms)));
        CheckPit(BayesPlots.Pit(rows, 40, 97), values, Marks(rows.CheckCalibration(40, 97)));

        double[] Marks(CalibrationReport report) => report.LeadingObservations
            .Select(item => rows.Single(row => row.Unit == item.Position).Value).ToArray();
    }

    [Fact]
    public void AFigureKeepsItsStylesAfterAnotherSeriesInASharedLegend()
    {
        var (model, fit) = Fit();
        var check = model.CheckPredictions(fit, "y", 19, cancellationToken: Token);
        var band = RankBand.Create(fit.Chains, fit.Draws, new Philox(97), pointCount: 10, iterations: 500, cancellationToken: Token);
        var other = Panel.Create(Mark.Line(Column.Copy([0d, 1]), Column.Copy([0d, 1])).WithKey("other").WithTitle("Other"));
        foreach (var figure in new[] { BayesPlots.Rank(fit.Quantities, band, 5), BayesPlots.Densities(check), BayesPlots.Pit(check, 23) })
        {
            var styles = FigureText.Styles(figure);
            Assert.Contains(styles, style => style.Contains(" dashes ", StringComparison.Ordinal) && !style.EndsWith("none", StringComparison.Ordinal));

            // A mark and its sample in the legend have the same color, so a sample with other dashes would add a style.
            var shared = Figure.Grid(1, 2, other, Assert.Single(figure.Panels)).WithSharedLegend();
            Assert.Equal([.. styles, .. FigureText.Styles(Figure.Single(other))], FigureText.Styles(shared));
        }
    }

    [Fact]
    public void ACallersLineWithTheKeyOfASeriesNeedsItsDashesInASharedLegend()
    {
        var (model, fit) = Fit();
        var densities = Assert.Single(BayesPlots.Densities(model.CheckPredictions(fit, "y", 19, cancellationToken: Token)).Panels);
        var line = Mark.Line(Column.Copy([0d, 1]), Column.Copy([0d, 0.5])).WithKey("observed").WithTitle("Observed")
            .WithColor(new Rgba32(187, 67, 24, 255)).WithLineWidth(3);

        Assert.False(Share(line).TryPrepare(out _, out var faults));
        Assert.Equal(PlotDiagnosticCode.InvalidData, Assert.Single(faults).Code);
        Assert.True(Share(line.WithDashes(LineDashes.Dashed)).TryPrepare(out _, out _));

        Figure Share(Layer layer) => Figure.Grid(1, 2, Panel.Create(layer), densities).WithSharedLegend();
    }

    [Fact]
    public void PitLeavesOutTheObservationsWithoutTrials()
    {
        var model = new Model();
        model.Observe("hits", new Binomial(model.Parameter("rate", new Beta(1, 1))), Response.Binomial([0, 3, 0, 9], [0, 10, 0, 10]));
        var fit = model.Sample(new NutsOptions(3) { Chains = 2, Warmup = 50, Draws = 20 }, cancellationToken: Token);
        var check = model.CheckPredictions(fit, "hits", 19, cancellationToken: Token);
        var values = check.Pit(23, Token);
        var report = check.CheckCalibration(23, cancellationToken: Token);
        Figure figure = BayesPlots.Pit(check, 23);
        CheckPit(figure, [values[1], values[3]], report.LeadingObservations.Select(item => values[item.Position]).ToArray());
        Assert.Contains("of 2 PIT values", FigureText.Description(figure), StringComparison.Ordinal);
        Assert.Contains("leaves out 2 observations without trials.", FigureText.Description(figure), StringComparison.Ordinal);

        LooPitValue[] rows = [new(5, 0.9, 0, false) { HasNoTrials = true }, new(2, 0.01, 0, false), new(4, 0.6, 0, false)];
        double[] uniforms = [0.9, 0.3, 0.5];
        figure = BayesPlots.Pit(rows, 40, uniforms);
        CheckPit(figure, [0.01, 0.6], [0.01]);
        Assert.Contains("leaves out 1 observation without trials.", FigureText.Description(figure), StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("values", () => BayesPlots.Pit(rows[..1], 40, 97));
    }

    private static void CheckPit(Figure figure, double[] values, double[] marked)
    {
        var cdf = EmpiricalDistribution.Create<double>(values);
        var segments = new List<(double[], double[])>();
        double previous = 0, probability = 0;
        foreach (var x in cdf.Points)
        {
            var next = cdf.CumulativeProbability(x);
            segments.Add(([previous, x, x], [probability, probability, next]));
            previous = x;
            probability = next;
        }

        if (previous < 1)
        {
            segments.Add(([previous, 1], [1, 1]));
        }

        Check(figure, "uniform", Lines([([0, 1], [0, 1])]));
        Check(figure, "pit", Lines(segments));
        Check(figure, "leading", Mark.Points(Column.Copy(marked),
            Column.Copy(marked.Select(cdf.CumulativeProbability).ToArray())));
    }

    private static Layer Lines(List<(double[] X, double[] Y)> lines)
    {
        static Column<double> Join(IEnumerable<double[]> parts) =>
            Column.Copy(parts.SelectMany(part => part.Append(double.NaN)).SkipLast(1).ToArray());
        return Mark.Line(Join(lines.Select(line => line.X)), Join(lines.Select(line => line.Y)));
    }

    // Layer equality includes the columns, their missing rows and the style. Normalize the title and the color before comparing.
    private static void Check(Figure figure, string key, Layer expected)
    {
        expected = key switch
        {
            "chains" or "simulated" or "uniform" => expected.WithDashes(LineDashes.Solid),
            "limits" or "observed" or "pit" => expected.WithDashes(LineDashes.Dashed),
            "leading" => expected.WithMarker(MarkerShape.Triangle),
            _ => expected,
        };
        var layer = Assert.Single(Assert.Single(figure.Panels).Layers, item => item.Key == key);
        Assert.Equal(Plain(expected.WithKey(key)), Plain(layer));

        Layer Plain(Layer layer)
        {
            var plain = layer.WithTitle("Data").WithColor(new Rgba32(0, 0, 0, 255)).WithOpacity(1);
            return key is "estimates" or "leading" ? plain : plain.WithLineWidth(2);
        }
    }

    // Every draw gives a unit the same log likelihood, so the score of the unit is that number.
    private static ModelRanking Ranking(string[] names)
    {
        var draws = Fit().Draws;
        return ModelRanking.Create(names.Reverse().Select(name => KeyValuePair.Create(name, Score(name switch
        {
            "best" => (-1, -2),
            "near" => (-3, -1),
            "over" => (-1e308, -7e307),
            "beyond" => (-1.02e308, -6.9e307),
            _ => (-8.6e307, -8.6e307),
        }))));

        PredictiveScore Score((double First, double Second) units)
        {
            double[] values = [.. Enumerable.Repeat(new[] { units.First, units.Second }, 2 * 50).SelectMany(pair => pair)];
            return PointwiseLogLikelihood.FromValues(draws, "y", LikelihoodKind.Density,
                new ReadOnlyTensorSpan<double>(values, [2, 50, 2]), [0, 0]).Waic(Token);
        }
    }

    private static (Model Model, Posterior Draws) Fit(double noise = 1)
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        model.Deterministic("twice", 2 * mu);
        model.Observe("y", new Normal(mu, noise), [-1d, 0, 0.1, 0.5, 0.8, 1, 2]);
        var draws = model.Sample(new NutsOptions(689) { Chains = 2, Warmup = 40, Draws = 50 }, cancellationToken: Token);
        return (model, draws);
    }
}
