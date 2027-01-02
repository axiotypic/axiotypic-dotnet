// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Categorical;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;
using Gallery = Axiotypic.Plot.FSharp.Tests.Gallery;
using ModelGallery = Axiotypic.Plot.FSharp.Tests.ModelGallery;

namespace Axiotypic.Plot.Tests;

/// <summary>Checks the numbers that figures of fitted models draw, without using the fits for the expected values.</summary>
public class ModelFigureTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly double[] _doses = [0.5, 1, 2, 4, 8];
    private static readonly int[] _responses = [1, 4, 9, 15, 19];

    [Fact]
    public void C25EachTiedCellKeepsItsNameAtItsOwnMidpoint()
    {
        var table = Opinions();
        var spec = LogLinearSpec.Create(table,
            GeneratorSet.Maximal(
                Generator.Of(table.Axes[0], table.Axes[1], table.Axes[2]), Generator.Of(table.Axes[2], table.Axes[3])),
            SamplingPlan.FixedTotal);
        var residuals = ModelGallery.adjustedResiduals(ModelGallery.fitTable(spec));

        // Equal counts with equal margins have equal residuals, but the fit can round them apart. Put the ties back.
        var tied = Array.ConvertAll(residuals, residual => Math.Round(residual, 9));
        var ranks = Figure.Single(Plots.QqPlot(tied, NormalDistribution.Standard)).Prepare(Token).GetTable("layer-1");
        var probabilities = ranks.Values<double>("probability");
        var theoretical = ranks.Values<double>("theoretical");
        var observed = ranks.Values<double>("observed");

        var unrounded = Figure.Single(Plots.QqPlot(residuals, NormalDistribution.Standard)).Prepare(Token).GetTable("layer-1").SourceRows;

        // Independence within each level of O gives every residual from the margins. Order equal values by cell.
        var direct = MarginResiduals(table);
        var order = Enumerable.Range(0, 72).OrderBy(cell => Math.Round(direct[cell], 9)).ThenBy(cell => cell).ToArray();
        Assert.Equal(order, ranks.SourceRows.Select(rows => Assert.Single(rows)));
        Assert.Empty(ranks.OmittedRows);

        // Without the rounding each set of tied cells still has the same ranks, in some order.
        Assert.Equal(order, unrounded.Select(rows => rows[0]).OrderBy(cell => Math.Round(direct[cell], 9)).ThenBy(cell => cell));
        for (var rank = 0; rank < 72; rank++)
        {
            Assert.Equal(direct[order[rank]], direct[unrounded[rank][0]], 1e-9);
            Assert.Equal(direct[order[rank]], observed[rank], 1e-9);
            Assert.Equal((rank + 0.5) / 72, probabilities[rank], 1e-14);
            Assert.Equal((rank + 0.5) / 72, NormalProbability(theoretical[rank]), 1e-14);
        }

        // From erfinv with 40 digits in mpmath.
        Assert.Equal("1/144", ranks.ExactValues("probability")[0]);
        Assert.Equal("143/144", ranks.ExactValues("probability")[71]);
        Assert.Equal(-2.4601243375600025, theoretical[0], 1e-13);
        Assert.Equal(-2.0368341317013885, theoretical[1], 1e-13);
        Assert.Equal(0.017408019974707847, theoretical[36], 1e-13);
        Assert.Equal(2.4601243375600025, theoretical[71], 1e-13);

        // A third of the counts equal their fitted value. They take the 24 ranks from 21 and keep their own names.
        Assert.All(observed.AsSpan(21, 24).ToArray(), residual => Assert.Equal(0, residual));
        Assert.NotEqual(0, observed[20]);
        Assert.NotEqual(0, observed[45]);
        Assert.Equal("R0 S0 O1 A0", Name(table, ranks.SourceRows[21][0]));
        Assert.Equal("R0 S0 O1 A5", Name(table, ranks.SourceRows[26][0]));
        Assert.Equal("R0 S1 O1 A0", Name(table, ranks.SourceRows[27][0]));
        Assert.Equal("R1 S1 O1 A5", Name(table, ranks.SourceRows[44][0]));

        // The highlighted count has the largest residual.
        Assert.Equal("R0 S0 O0 A0", Name(table, ranks.SourceRows[71][0]));
        Assert.Equal(2.823093797, observed[71], 5e-9);
    }

    [Fact]
    public void C25ACellWithoutAResidualIsReportedOrLeftOutByItsOwnIndex()
    {
        // The last column has one possible cell, so its count is always fitted exactly and has no adjusted residual.
        var row = TableAxis.Create<int>("row", [0, 1]);
        var column = TableAxis.Create<int>("column", [0, 1, 2]);
        var support = CellMask.Create([true, true, true, true, true, false]);
        var table = CountTable.Create([row, column], [3, 4, 5, 6, 9, 0], support);
        var fit = ModelGallery.fitTable(LogLinearSpec.Create(
            table, GeneratorSet.Maximal(Generator.Of(row), Generator.Of(column)), SamplingPlan.Poisson));
        var residuals = ModelGallery.adjustedResiduals(fit);

        Assert.False(Figure.Single(Plots.QqPlot(residuals, NormalDistribution.Standard)).TryPrepare(out _, out var problems));
        var fsharp = ModelGallery.cellQuantiles(fit);
        Assert.True(fsharp.IsError);
        Assert.Equal([(PlotDiagnosticCode.InvalidData, "y", 2), (PlotDiagnosticCode.InvalidData, "y", 5)], problems.Select(Place));
        Assert.Equal(problems.Select(Place), fsharp.ErrorValue.Select(Place));

        var panel = Plots.QqPlot(Column.Copy(residuals), NormalDistribution.Standard, MissingObservationHandling.Omit);
        var ranks = Figure.Single(panel).Prepare(Token).GetTable("layer-1");
        Assert.Equal([2, 5], ranks.OmittedRows);
        Assert.Equal(["0.125", "0.375", "0.625", "0.875"], ranks.ExactValues("probability"));
        // The other four cells form a two by two table. 3 × 9 exceeds 4 × 6, so cells 0 and 4 are above their fitted values.
        Assert.Equal([1, 3], ranks.SourceRows.Take(2).Select(rows => rows[0]).Order());
        Assert.Equal([0, 4], ranks.SourceRows.Skip(2).Select(rows => rows[0]).Order());

        static (PlotDiagnosticCode, string?, int?) Place(PlotDiagnostic problem) => (problem.Code, problem.Channel, problem.Row);
    }

    [Fact]
    public void ResidualsKeepTheNamesOfTheirCells()
    {
        string[] machines = ["A", "B", "C", "D"];
        string[] days = ["Mon", "Tue", "Wed", "Thu", "Fri"];
        long[] counts = [19, 24, 17, 22, 21, 14, 18, 15, 20, 12, 25, 23, 28, 21, 43, 16, 13, 19, 17, 15];
        var machine = TableAxis.Create("machine", machines);
        var day = TableAxis.Create("day", days);
        var terms = GeneratorSet.Maximal(Generator.Of(machine), Generator.Of(day));
        var spec = LogLinearSpec.Create(CountTable.Create([machine, day], counts), terms, SamplingPlan.Poisson);
        var fit = Assert.IsType<TableFitResult.Regular>(LogLinear.Fit(spec)).Fit;
        var residuals = TableDiagnostics.From(fit, TestContext.Current.CancellationToken).Series
            .Select(cell => cell.AdjustedResidual).ToArray();
        var cells = Mark.QqPlot(residuals, NormalDistribution.Standard).WithKey("cells");
        var ranks = Figure.Single(Panel.Create(cells)).Prepare(Token).GetTable("cells");

        // Work out each residual from the margins, then name the cells in order of size.
        var rows = Enumerable.Range(0, 4).Select(i => counts.Skip(5 * i).Take(5).Sum()).ToArray();
        var columns = Enumerable.Range(0, 5).Select(j => counts.Where((_, cell) => cell % 5 == j).Sum()).ToArray();
        var direct = counts.Select((count, cell) => Residual(count, rows[cell / 5], columns[cell % 5], 402)).ToArray();
        var order = Enumerable.Range(0, 20).OrderBy(cell => direct[cell]).ToArray();
        Assert.Equal(order, ranks.SourceRows.Select(source => Assert.Single(source)));
        var observed = ranks.Values<double>("observed");
        var probabilities = ranks.Values<double>("probability");
        var theoretical = ranks.Values<double>("theoretical");
        for (var rank = 0; rank < 20; rank++)
        {
            Assert.Equal(direct[order[rank]], observed[rank], 1e-9);
            Assert.Equal((rank + 0.5) / 20, probabilities[rank], 1e-14);
            Assert.Equal((rank + 0.5) / 20, NormalProbability(theoretical[rank]), 1e-14);
        }

        var names = order.Select(cell => Math.Abs(direct[cell]) > 2 ? $"{machines[cell / 5]}, {days[cell % 5]}" : null).ToArray();
        Assert.Equal(["C, Fri"], names.OfType<string>());
        var labels = Mark.Text([.. theoretical], [.. observed], names).WithTextPlacement(TextPlacement.Left).WithKey("names");
        var equal = Mark.Line([-3, 3], [-3, 3]).WithKey("equal").WithDashes(LineDashes.Dashed).WithOpacity(0.5);
        var panel = Panel.Create(equal, cells, labels)
            .WithX(Axis.Linear(new Range<int>(-3, 3)).WithTitle("Standard normal quantile"))
            .WithY(Axis.Linear(new Range<int>(-3, 3)).WithTitle("Adjusted residual"));
        var figure = Figure.Single(panel).WithTitle("Residuals of defects by machine and day");

        CompareLanguages(figure, ModelGallery.residualQuantiles());
    }

    [Fact]
    public void C19BothCurvesUseOneGridAndTheirOwnLink()
    {
        // mpmath solved both score equations with 40 digits. The README of the categorical tests gives the data.
        double[] logits = [-1.5183802420158238, 1.9802306750160765];
        double[] probits = [-0.87898913004292343, 1.1546498853957116];
        double[] logitShares = [0.052601680376511571, 0.17970016085206395, 0.46361718527193782, 0.77325842539388622, 0.93082254810560043];
        double[] probitShares = [0.046543733174831577, 0.18970358480290981, 0.46865677395062839, 0.7647591438259749, 0.93600019618315557];

        var figure = DoseCurves();
        var prepared = figure.Prepare(Token);
        Assert.Equal([("logit", "Logit"), ("probit", "Probit"), ("observed", "Observed")],
            figure.Panels[0]!.Layers.Select(layer => (layer.Key!, layer.Title!)));
        Check("logit", logits, logitShares, predictor => 1 / (1 + Math.Exp(-predictor)));
        Check("probit", probits, probitShares, NormalProbability);
        var observed = prepared.Panels[0].Layers[2].Channels;
        Assert.Equal(_doses, Assert.IsType<PreparedColumn<double>>(observed[0]).Values.Values);
        Assert.Equal([0.05, 0.2, 0.45, 0.75, 0.95], Assert.IsType<PreparedColumn<double>>(observed[1]).Values.Values);

        CompareLanguages(figure, ModelGallery.doseCurves());

        void Check(string key, double[] line, double[] shares, Func<double, double> mean)
        {
            var curve = prepared.GetTable(key);
            var x = curve.Values<double>("x");
            var y = curve.Values<double>("y");
            Assert.Empty(curve.OmittedRows);
            Assert.Equal(Enumerable.Range(0, 121).Select(i => 0.5 + (i / 16.0)), x);
            for (var i = 0; i < x.Length; i++)
                Near(mean(line[0] + (line[1] * Math.Log(x[i]))), y[i]);

            // The tested doses are on the grid, and the first and the last are its endpoints.
            Assert.Equal((_doses[0], _doses[^1]), (x[0], x[^1]));
            for (var i = 0; i < _doses.Length; i++)
                Near(shares[i], y[x.IndexOf(_doses[i])]);
        }
    }

    [Fact]
    public void C19ThePublishedLinePassesAHalfAtThePublishedMedianDose()
    {
        // The worked check gives this intercept and slope. Its doses are not in the repository.
        var panel = Plots.Function(dose => MeanLink.Logit.GetMean(3.8746668850 + (2.7122145620 * Math.Log(dose))), new(0.125, 0.5), 97);
        var curve = Figure.Single(panel).Prepare(Token).GetTable("layer-1");
        var x = curve.Values<double>("x");
        var y = curve.Values<double>("y");
        Assert.Equal(Enumerable.Range(0, 97).Select(i => 0.125 + (i / 256.0)), x);

        // From the published line with 40 digits in mpmath, at both ends and at two doses between them.
        Near(0.14613718421555276, y[0]);
        Near(0.528653354502559, y[x.IndexOf(0.25)]);
        Near(0.77108493713264295, y[x.IndexOf(0.375)]);
        Near(0.88023980506446211, y[96]);

        // The published median lies in the one interval where the curve passes a half.
        var after = Enumerable.Range(0, 97).First(i => y[i] > 0.5);
        Assert.InRange(0.2396444401, x[after - 1], x[after]);
    }

    [Fact]
    public void C19ALogDoseCurveNeedsPositiveDosesAndAFiniteSlope()
    {
        var line = ModelGallery.fitCurve(_responses, MeanLink.Logit);
        double Share(double dose) => MeanLink.Logit.GetMean(line[0] + (line[1] * Math.Log(dose)));
        var curve = Figure.Single(Plots.Function(Share, new(-0.75, 1.25), 5)).Prepare(Token).GetTable("layer-1");
        Assert.Equal([-0.75, -0.25, 0.25, 0.75, 1.25], curve.Values<double>("x"));
        Assert.Equal([0, 1], curve.OmittedRows);

        // The logarithm of zero is not finite, and the link refuses it.
        Assert.Throws<ArgumentOutOfRangeException>("predictor", () => Plots.Function(Share, new(0, 8), 9));

        // No one responds below a dose of 2 and everyone does above it, so no finite slope fits best.
        int[] separated = [0, 0, 20, 20, 20];
        Assert.Throws<InvalidOperationException>(() => FitCurve(separated, MeanLink.Logit));
        Assert.Throws<InvalidOperationException>(() => ModelGallery.fitCurve(separated, MeanLink.Probit));
    }

    private static Figure DoseCurves()
    {
        var shares = Mark.Points(_doses, Array.ConvertAll(_responses, count => count / 20.0));
        var panel = Panel.Create(
                Curve(MeanLink.Logit).WithKey("logit").WithTitle("Logit"),
                Curve(MeanLink.Probit).WithKey("probit").WithTitle("Probit").WithDashes(LineDashes.Dashed),
                shares.WithKey("observed").WithTitle("Observed"))
            .WithX(Axis.Linear().WithTitle("Dose"))
            .WithY(Axis.Linear(new Range<int>(0, 1)).WithTitle("Probability of a response"));
        return Figure.Single(panel).WithTitle("Two curves for the same responses");

        static Layer Curve(MeanLink link)
        {
            var line = FitCurve(_responses, link);
            return Mark.Function(dose => link.GetMean(line[0] + (line[1] * Math.Log(dose))), new(0.5, 8), 121);
        }
    }

    private static CoefficientVector FitCurve(int[] responses, MeanLink link)
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("log dose", Array.ConvertAll(_doses, Math.Log)).Build();
        var response = Response.Binomial(responses, trials: 20);
        return Glm.Fit(GlmSpec.Create(design, response, link, VarianceLaw.Binomial)).GetFitOrThrow().Coefficients;
    }

    /// <summary>The constructed table of InfluenceTests, with the margins of the worked check for C25.</summary>
    private static CountTable Opinions()
    {
        // The first level of O has totals of 80 in its first row, 281 in its first column and 1548 in all.
        long[] first = [24, 11, 11, 11, 11, 12, 85, 80, 81, 81, 81, 81, 86, 81, 80, 80, 81, 81, 86, 81, 81, 81, 81, 80];
        var counts = new long[72];
        for (int cell = 0, other = 0; cell < 72; cell++)
            counts[cell] = cell % 18 < 6 ? first[(cell / 18 * 6) + (cell % 6)] : other++ < 21 ? 18 : 17;

        return CountTable.Create(
            [
                TableAxis.Create<int>("R", [0, 1]),
                TableAxis.Create<int>("S", [0, 1]),
                TableAxis.Create<int>("O", [0, 1, 2]),
                TableAxis.Create<int>("A", [0, 1, 2, 3, 4, 5]),
            ],
            counts);
    }

    private static double[] MarginResiduals(CountTable table)
    {
        var rows = new long[12];
        var columns = new long[18];
        var levels = new long[3];
        for (var cell = 0; cell < 72; cell++)
        {
            rows[cell / 6] += table.Counts[cell];
            columns[cell % 18] += table.Counts[cell];
            levels[cell / 6 % 3] += table.Counts[cell];
        }

        return [.. Enumerable.Range(0, 72).Select(cell =>
            Residual(table.Counts[cell], rows[cell / 6], columns[cell % 18], levels[cell / 6 % 3]))];
    }

    /// <summary>The adjusted residual of a cell under independence, from its count and margins.</summary>
    private static double Residual(long count, double row, double column, double total)
    {
        var mean = row * column / total;
        return (count - mean) / Math.Sqrt(mean * (1 - (row / total)) * (1 - (column / total)));
    }

    private static string Name(CountTable table, int cell) =>
        string.Join(' ', table.GetCoordinates(cell).Zip(table.Axes, (level, axis) => $"{axis.Name}{level}"));

    /// <summary>Adds the density times z + z³/3 + z⁵/(3 × 5) + ... to a half. Its terms all have the sign of z.</summary>
    private static double NormalProbability(double z)
    {
        // The series overflows and never ends for a large value. Every quantile in these tests is within 3 of zero.
        Assert.InRange(z, -3.0, 3.0);
        var (sum, term) = (z, z);
        for (var k = 3; Math.Abs(term) > 1e-18; k += 2)
            sum += term *= z * z / k;
        return 0.5 + (sum * Math.Exp(-z * z / 2) / Math.Sqrt(2 * Math.PI));
    }

    // The tolerance that the categorical plan sets before any run.
    private static void Near(double expected, double actual) => Assert.Equal(expected, actual, 1e-10 + (1e-8 * Math.Abs(expected)));

    private static void CompareLanguages(Figure csharp, Figure fsharp)
    {
        Assert.Equal(csharp.Prepare().Summary, fsharp.Prepare().Summary);
        Assert.Equal(TableEmitter.Write(csharp.Prepare()), TableEmitter.Write(fsharp.Prepare()));
        Assert.Empty(csharp.Layout(TestContext.Current.CancellationToken).Diagnostics);
        Assert.Equal(Gallery.write(csharp), Gallery.write(fsharp));
    }
}
