// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class InfluenceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static TableAxis Axis(string name) => TableAxis.Create<int>(name, [0, 1]);

    [Theory]
    [InlineData(1)]
    [InlineData(1e180)]
    [InlineData(1e-180)]
    public void C25ScoreUnitsDoNotChangeTheEffectOfDeletingACell(double scale)
    {
        var x = TableAxis.Create<int>("x", [0, 1, 2, 3]);
        var table = CountTable.Create([x], [10, 10, 9, 11]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.Poisson);
        var score = ScoreTerms.Polynomial(x, [0, 0, scale, scale], 1);
        var fit = LogLinearTests.Regular(LogLinear.FitScored(spec, [score], cancellationToken: Token));
        var cells = TableDiagnostics.From(fit, Token);
        var step = cells.OneStep(3);
        var exact = cells.DeleteCell(3, Token);
        Assert.Null(step.Ineligibility);
        Assert.Null(exact.Ineligibility);

        // Each pair has its own mean. Removing 11 changes the second mean from 10 to 9.
        // One step changes its log by -1/10. The exact change is log(9/10).
        Assert.Equal(-0.1, scale * step.ParameterChanges[1], 1e-10);
        Assert.Equal(Math.Log(0.9), scale * exact.ParameterChanges[1], 1e-10);
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(i < 2 ? 0 : -1, step.FittedChanges[i], 1e-9);
            Assert.Equal(i < 2 ? 0 : -1, exact.FittedChanges[i], 1e-9);
        }
    }

    [Fact]
    public void C25ALargeDevianceInAnotherProfileDoesNotHideTheIndicatorTest()
    {
        var a = Axis("A");
        var table = CountTable.Create([a, Axis("B")], [9_999_999, 10_000_001, 1_000_000_000, 100_000_000]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a)), SamplingPlan.FixedBy(a));
        var fit = LogLinearTests.Regular(LogLinear.Fit(spec));
        var indicator = TableDiagnostics.From(fit, Token).CellOutlier(0, Token);
        Assert.Null(indicator.Ineligibility);
        // The second pair has the same mean in both fits. For the first pair m ± 1 against m,
        // expanding the two log ratios gives 2/m + 1/(3m³) + ... with m = 10⁷.
        Assert.Equal(2e-7, indicator.OutlierTest!.Value.Statistic, 1e-12);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(149_999)]
    [Trait("Tier", "Slow")]
    public void C25TheIndicatorTestAgreesWithTheLargestCountFirstOrLast(int cell)
    {
        var a = TableAxis.Create<int>("A", [.. Enumerable.Range(0, 300)]);
        var b = TableAxis.Create<int>("B", [.. Enumerable.Range(0, 500)]);
        var counts = new long[150_000];
        Array.Fill(counts, 60L);
        counts[1] = 26;
        counts[cell] = 94;
        var table = CountTable.Create([a, b], counts);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.Poisson);
        var fit = LogLinearTests.Regular(LogLinear.Fit(spec, new(), Token));
        var indicator = TableDiagnostics.From(fit, Token).CellOutlier(cell, Token);
        Assert.Null(indicator.Ineligibility);
        // The indicator splits the total N = 9,000,000 into 94 and N - 94.
        // Twice the log likelihood gain is 2[94 log(94/60) + (N - 94) log((N - 94)/(N - 60))].
        Assert.Equal(16.4027698144683, indicator.OutlierTest!.Value.Statistic, 1e-11);
    }

    [Fact]
    public void C25TheIndicatorTestAllowsForTheStoppingTolerance()
    {
        var table = CountTable.Create([TableAxis.Create<int>("A", [0, 1, 2])], [1, 1, 2]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.Poisson);
        var options = new LogLinearOptions { Counts = new() { Tolerance = 1e-5 } };
        var fit = LogLinearTests.Regular(LogLinear.Fit(spec, options, Token));
        var indicator = TableDiagnostics.From(fit, Token).CellOutlier(0, Token);
        Assert.Null(indicator.Ineligibility);
        // The common mean is 4/3. The indicator gives means 1, 3/2 and 3/2.
        var expected = 2 * (Math.Log(3.0 / 4) + 3 * Math.Log(9.0 / 8));
        Assert.Equal(expected, indicator.OutlierTest!.Value.Statistic, 1e-13);
    }

    [Fact]
    public void C25AnIndicatorCanFitTwoLargeCountsExactly()
    {
        var table = CountTable.Create([Axis("A")], [999_980_000, 1_000_020_000]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.Poisson);
        var fit = LogLinearTests.Regular(LogLinear.Fit(spec));
        var indicator = TableDiagnostics.From(fit, Token).CellOutlier(0, Token);
        Assert.Null(indicator.Ineligibility);
        // For counts m ± d the first two terms are 2d²/m + d⁴/(3m³). The rest sum to less than 10⁻¹⁹.
        Assert.Equal(0.8000000000533333, indicator.OutlierTest!.Value.Statistic, 1e-10);
    }

    [Fact]
    public void C25OnlyIdentifiedContrastsHaveAChange()
    {
        var fit = LogLinearTests.Regular(LogLinear.Fit(TableBasisTests.StructuralTable()));
        var change = TableDiagnostics.From(fit, Token).DeleteCell(0, Token);
        Assert.Null(change.Ineligibility);
        var rank = fit.Basis.ColumnRank;
        var alias = Assert.Single(rank.AliasedColumns);
        var unidentified = Contrast.ForColumn(rank.Schema.Columns[alias.Index]);
        var identified = fit.Basis.CreateContrast([0, 1], [1, -1]);
        Assert.Equal(0, change.ContrastChanges(identified)[0], 1e-10);
        Assert.Throws<ArgumentException>("contrast", () => change.ContrastChanges(Contrast.Stack(identified, unidentified)));
    }

    private static (CountTable Table, GeneratorSet Terms) Opinion()
    {
        var r = Axis("R");
        var s = Axis("S");
        var o = TableAxis.Create<int>("O", [0, 1, 2]);
        var a = TableAxis.Create<int>("A", [0, 1, 2, 3, 4, 5]);
        // Construct the four rows of O=0 to give margins 80 and 281, stratum total 1548.
        long[] stratum = [24, 11, 11, 11, 11, 12, 85, 80, 81, 81, 81, 81, 86, 81, 80, 80, 81, 81, 86, 81, 81, 81, 81, 80];
        var counts = new long[72];
        for (int i = 0, j = 0; i < counts.Length; i++)
            counts[i] = i % 18 < 6 ? stratum[i / 18 * 6 + i % 6] : j++ < 21 ? 18 : 17;
        var table = CountTable.Create([r, s, o, a], counts);
        var terms = GeneratorSet.Maximal(Generator.Of(r, s, o), Generator.Of(o, a));
        return (table, terms);
    }

    [Fact]
    public void C25TheHighlightedCountIsTheMostInfluentialOfSeventyTwo()
    {
        var (table, terms) = Opinion();
        Assert.Equal(2385, table.Total);
        var spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedTotal);
        var fit = Assert.IsType<TableFitResult.Regular>(LogLinear.Fit(spec)).Fit;
        var result = TableDiagnostics.From(fit, Token);
        var cell = result.Series.MaxBy(item => item.CookDistance);
        Assert.Equal(0, cell.Cell);
        Assert.Equal(27, result.Series.Sum(item => item.Leverage), 1e-9);
        Assert.Equal(80.0 * 281 / 1548, Decomposable.Fit(spec, cancellationToken: Token).FittedCounts[0], 1e-10);
        Assert.Equal(0.2238230208, cell.Leverage, 5e-11);
        Assert.Equal(2.823093797, cell.AdjustedResidual, 5e-9);
        Assert.Equal(0.08511984939, cell.CookDistance, 5e-10);
        Assert.Equal(1.778180926, cell.StandardError, 5e-9);
        Assert.NotNull(result.DeleteCell(0, Token).Ineligibility);
        var indicator = result.CellOutlier(0, Token);
        Assert.Null(indicator.Ineligibility);
        Assert.Equal(24, indicator.FittedChanges[0] + fit.FittedCounts[0], 1e-8);
        Assert.Equal(1, indicator.OutlierTest!.Value.DegreesOfFreedom);
    }

    // Each O stratum is a four by six table with RS rows and A columns. A varies fastest.
    private static IEnumerable<(int Cell, double Row, double Column, double Total)> Margins(CountTable table)
    {
        var axes = table.Axes;
        var rows = table.Margin(axes[0], axes[1], axes[2]);
        var columns = table.Margin(axes[2], axes[3]);
        var strata = table.Margin(axes[2]);
        for (var i = 0; i < table.Counts.Length; i++)
            yield return (i, rows[i / 6], columns[i % 18], strata[i / 6 % 3]);
    }

    [Fact]
    public void C25EveryCellAgreesWithIndependenceWithinItsStratum()
    {
        var (table, terms) = Opinion();
        var fit = LogLinearTests.Regular(LogLinear.Fit(LogLinearSpec.Create(table, terms, SamplingPlan.FixedTotal)));
        var cells = TableDiagnostics.From(fit, Token);
        Assert.Equal(72, cells.Series.Count);
        foreach (var (i, r, c, n) in Margins(table))
        {
            var mean = r * c / n;
            var h = (r + c - mean) / n;
            var observed = table.Counts[i];
            var pearson = (observed - mean) / Math.Sqrt(mean);
            var deviance = 2 * (observed * Math.Log(observed / mean) - (observed - mean));
            var cell = cells.Series[i];
            Assert.Equal(i, cell.Cell);
            Assert.Null(cell.Ineligibility);
            Assert.Equal(h, cell.Leverage, 1e-10);
            Assert.Equal(pearson, cell.Pearson, 1e-9);
            Assert.Equal(Math.CopySign(Math.Sqrt(deviance), observed - mean), cell.Deviance, 1e-9);
            Assert.Equal(pearson / Math.Sqrt(1 - h), cell.AdjustedResidual, 1e-9);
            Assert.Equal(mean * (h - mean / table.Total), cell.StandardError * cell.StandardError, 1e-9);

            // Cook distance is the sum of squared changes in units of Poisson variance, per parameter.
            var step = cells.OneStep(i);
            Assert.Null(step.Ineligibility);
            var distance = 0.0;
            for (var j = 0; j < cells.Series.Count; j++)
                distance += step.FittedChanges[j] * step.FittedChanges[j] / fit.FittedCounts[j];
            Assert.Equal(distance / 27, cell.CookDistance, 1e-10);
        }
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void C25TheIndicatorAndDeletionAgreeAwayFromTheSelectedCell()
    {
        var (table, terms) = Opinion();
        var fit = LogLinearTests.Regular(LogLinear.Fit(LogLinearSpec.Create(table, terms, SamplingPlan.Poisson)));
        var cells = TableDiagnostics.From(fit, Token);
        foreach (var (i, r, c, n) in Margins(table))
        {
            // Group the other rows and columns together. The indicator fits all four block totals.
            // Deletion fits the other three and predicts the missing block by independence.
            var count = table.Counts[i];
            var opposite = n - r - c + count;
            var prediction = (r - count) * (c - count) / opposite;
            var statistic = 2 * (Term(count, r * c / n) + Term(r - count, r * (n - c) / n)
                + Term(c - count, (n - r) * c / n) + Term(opposite, (n - r) * (n - c) / n));
            var deletion = cells.DeleteCell(i, Token);
            var indicator = cells.CellOutlier(i, Token);
            Assert.Null(deletion.Ineligibility);
            Assert.Null(indicator.Ineligibility);
            Assert.Equal(statistic, indicator.OutlierTest!.Value.Statistic, 1e-8);
            Assert.Equal(count, fit.FittedCounts[i] + indicator.FittedChanges[i], 1e-8);
            Assert.Equal(prediction, fit.FittedCounts[i] + deletion.FittedChanges[i], 1e-8);
            for (var j = 0; j < table.Counts.Length; j++)
            {
                if (j != i)
                    Assert.Equal(deletion.FittedChanges[j], indicator.FittedChanges[j], 1e-8);
            }
        }

        static double Term(double observed, double expected) => observed * Math.Log(observed / expected);
    }

    [Fact]
    public void C25DeletingAPoissonObservationPredictsItFromTheOtherThree()
    {
        var a = Axis("A");
        var b = Axis("B");
        var table = CountTable.Create([a, b], [101, 100, 100, 100]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b)), SamplingPlan.Poisson);
        var fit = Assert.IsType<TableFitResult.Regular>(LogLinear.Fit(spec)).Fit;
        var diagnostics = TableDiagnostics.From(fit, Token);
        var exact = diagnostics.DeleteCell(0, Token);
        var step = diagnostics.OneStep(0);
        var indicator = diagnostics.CellOutlier(0, Token);
        Assert.Null(exact.Ineligibility);
        Assert.Null(step.Ineligibility);
        Assert.Null(indicator.Ineligibility);
        // The three other observations form a saturated design. The missing mean is 100 × 100 / 100.
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(100 - fit.FittedCounts[i], exact.FittedChanges[i], 1e-8);
            Assert.Equal(exact.FittedChanges[i], step.FittedChanges[i], 0.01);
        }

        Assert.Equal(fit.Deviance, indicator.OutlierTest!.Value.Statistic, 1e-9);
        var row = fit.Basis.CreateContrast([0], [1]);
        Assert.Equal(Math.Log(100 / fit.FittedCounts[0]), exact.ContrastChanges(row)[0], 1e-9);
        for (var i = 0; i < fit.Rank; i++)
        {
            Assert.Equal(exact.ParameterChanges[i], step.ParameterChanges[i], 0.0001);
            Assert.Equal(exact.ParameterChanges[i], indicator.ParameterChanges[i], 1e-8);
        }
    }

    [Fact]
    public void C25DeletingAnObservedZeroKeepsItsExposureAndDoesNotChangeSupport()
    {
        var a = Axis("A");
        var b = Axis("B");
        var table = CountTable.Create([a, b], [0, 2, 3, 4]);
        var terms = GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b));
        var spec = LogLinearSpec.Create(table, terms, SamplingPlan.Poisson, Offset.Fixed([Math.Log(2), 0, 0, 0]));
        var fit = LogLinearTests.Regular(LogLinear.Fit(spec));
        var cells = TableDiagnostics.From(fit, Token);
        var deletion = cells.DeleteCell(0, Token);
        Assert.Null(deletion.Ineligibility);
        // Predict the rate 2 × 3 / 4 from the other cells, then double it for this exposure.
        Assert.Equal(3, fit.FittedCounts[0] + deletion.FittedChanges[0], 1e-9);
        Assert.True(cells.Spec.Table.Support[0]);
        Assert.Equal(0, cells.Spec.Table.Counts[0]);
        var indicator = cells.CellOutlier(0, Token);
        Assert.NotNull(indicator.Ineligibility);
        Assert.Null(indicator.OutlierTest);
        // Removing the other observation in this row leaves only the zero. No finite refit exists.
        Assert.NotNull(cells.DeleteCell(1, Token).Ineligibility);
        Assert.NotNull(cells.CellOutlier(1, Token).Ineligibility);
    }

    [Fact]
    public void C25AUniqueColumnHasUnitLeverageEvenWithResidualDegreesOfFreedom()
    {
        var a = Axis("A");
        var b = TableAxis.Create<int>("B", [0, 1, 2]);
        var table = CountTable.Create([a, b], [3, 4, 5, 6, 8, 0], CellMask.Create([true, true, true, true, true, false]));
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b)), SamplingPlan.Poisson);
        var fit = Assert.IsType<TableFitResult.Regular>(LogLinear.Fit(spec)).Fit;
        Assert.Equal(1, fit.DegreesOfFreedom);
        var diagnostics = TableDiagnostics.From(fit, Token);
        Assert.Equal(1, diagnostics.Series[2].Leverage, 1e-12);
        Assert.True(double.IsNaN(diagnostics.Series[2].AdjustedResidual));
        Assert.Equal("Unit leverage.", diagnostics.DeleteCell(2, Token).Ineligibility);
        Assert.Equal("Structural zero.", diagnostics.Series[5].Ineligibility);
        Assert.Null(diagnostics.Series[0].Ineligibility);
    }

    [Fact]
    public void C25NoOrdinaryInfluenceForASaturatedFitOrAForcedZero()
    {
        var a = Axis("A");
        var b = Axis("B");
        var table = CountTable.Create([a, b], [0, 2, 3, 4]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a, b)), SamplingPlan.Poisson);
        var options = new LogLinearOptions { Boundary = BoundaryPolicy.Extend };
        var face = Assert.IsType<TableFitResult.Extended>(LogLinear.Fit(spec, options, Token)).Fit;
        var diagnostics = TableDiagnostics.FromExtended(face, Token);
        Assert.Equal("Forced zero.", diagnostics.Series[0].Ineligibility);
        Assert.True(double.IsNaN(diagnostics.Series[1].CookDistance));
        Assert.NotNull(diagnostics.CellOutlier(1, Token).Ineligibility);
        var regular = LogLinearSpec.Create(CountTable.Create([a, b], [1, 2, 3, 4]),
            GeneratorSet.Maximal(Generator.Of(a, b)), SamplingPlan.Poisson);
        var saturated = TableDiagnostics.From(Assert.IsType<TableFitResult.Regular>(LogLinear.Fit(regular)).Fit, Token);
        Assert.NotNull(saturated.OneStep(2).Ineligibility);
    }
}
