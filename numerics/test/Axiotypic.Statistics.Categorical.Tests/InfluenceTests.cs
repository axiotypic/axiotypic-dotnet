// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class InfluenceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static TableAxis Axis(string name) => TableAxis.Create<int>(name, [0, 1]);

    [Fact]
    public void C25TheHighlightedCountIsTheMostInfluentialOfSeventyTwo()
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
        Assert.Equal(2385, table.Total);
        var terms = GeneratorSet.Maximal(Generator.Of(r, s, o), Generator.Of(o, a));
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
        var row = fit.Basis.Contrast([0], [1]);
        Assert.Equal(Math.Log(100 / fit.FittedCounts[0]), exact.ContrastChanges(row)[0], 1e-9);
        for (var i = 0; i < fit.Rank; i++)
        {
            Assert.Equal(exact.ParameterChanges[i], step.ParameterChanges[i], 0.0001);
            Assert.Equal(exact.ParameterChanges[i], indicator.ParameterChanges[i], 1e-8);
        }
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
