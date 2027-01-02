// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Testing;

namespace Axiotypic.Plot.Tests;

public class ResidualTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void PreparingCompletePairsDoesNotAllocateAnArrayForEverySourceRow()
    {
        const int count = 10_000;
        var values = new double[count];
        var figure = Figure.Single(Panel.Create(Mark.Residuals(values, values)));
        var prepared = figure.Prepare(Token);

        // Two complete columns need only one run. Even one reference per pair would exceed this budget.
        var allocated = AllocationCounter.Allocated(figure.Prepare);
        Assert.True(allocated < count * sizeof(int), $"Allocated {allocated} bytes for {count} complete pairs.");

        var table = prepared.GetTable("layer-1");
        var rows = table.SourceRows;
        Assert.Equal(count, rows.Length);
        Assert.Equal(count - 1, Assert.Single(rows[^1]));
        Assert.True(rows.Equals(table.SourceRows));
    }

    [Fact]
    public void ATableKeepsTheSameRowsAsTheDrawingAcrossLeadingInternalAndTrailingGaps()
    {
        var values = new[] { double.NaN, 1, 2, double.NaN, double.NaN, 5, double.NaN };
        var table = Figure.Single(Plots.Residuals(values, values)).Prepare(Token).GetTable("residuals");

        Assert.Equal([1, 2, 5], table.SourceRows.Select(row => Assert.Single(row)));
        Assert.Equal([0, 3, 4, 6], table.OmittedRows);
        Assert.Equal([1, 2, 5], table.Values<double>("fitted"));
        Assert.Equal([1, 2, 5], table.Values<double>("residual"));
    }

    [Fact]
    public void UsesTheSolversResidualsInInputOrder()
    {
        // For an intercept of 1 and slope of 2 the residuals sum to zero and are orthogonal to x.
        var design = new ReadOnlyTensorSpan<int>([1, 0, 1, 1, 1, 10], [3, 2]);
        var fit = LeastSquares.Solve(design, new[] { 10, -7, 22 });
        var panel = Plots.Residuals(fit);
        var table = Figure.Single(panel).Prepare(Token).GetTable("residuals");
        Assert.Equal(["fitted", "residual"], table.Names);
        Assert.Equal(fit.FittedValues.ToArray(), table.Values<double>("fitted"));
        Assert.Equal(fit.Residuals.ToArray(), table.Values<double>("residual"));
        var residuals = table.Values<double>("residual");
        Assert.Equal(9, residuals[0], 1e-12);
        Assert.Equal(-10, residuals[1], 1e-12);
        Assert.Equal(1, residuals[2], 1e-12);
        Assert.Equal([0, 1, 2], table.SourceRows.Select(rows => Assert.Single(rows)));
        Assert.Equal(Mark.Residuals(fit), Mark.Residuals(fit.FittedValues, fit.Residuals));
        Assert.Equal(panel, FSharp.Plots.residualsOfFit(fit));
        Assert.Equal(Mark.Residuals(fit), FSharp.Mark.residualsOfFit(fit));
    }

    [Fact]
    public void SummaryNamesNumericReferencesWithoutRoundingLargeIntegers()
    {
        var panel = Panel.Create(Mark.RuleX(9007199254740993L), Mark.RuleY(0.1));
        var summary = Figure.Single(panel).Prepare(Token).Summary;
        Assert.Contains("vertical rule at x = 9007199254740993", summary, StringComparison.Ordinal);
        Assert.Contains("horizontal rule at y = 0.1", summary, StringComparison.Ordinal);
    }

    [Fact]
    public void CopiesSignedPairsWithoutSortingOrSubtracting()
    {
        double[] fitted = [5, double.NaN, 2, 99, 5];
        double[] residuals = [-1, 90, 0, double.NaN, double.Epsilon];
        var layer = Mark.Residuals(fitted, residuals);
        fitted[0] = 11;
        residuals[4] = 12;
        var prepared = Figure.Single(Panel.Create(layer)).Prepare(Token);
        var table = prepared.GetTable("layer-1");
        Assert.Equal([5.0, 2, 5], table.Values<double>("fitted"));
        Assert.Equal([-1.0, 0, double.Epsilon], table.Values<double>("residual"));
        Assert.Equal([0, 2, 4], table.SourceRows.Select(rows => Assert.Single(rows)));
        Assert.Equal([1, 3], table.OmittedRows);
        Assert.Contains("3 observations, 2 omitted.", prepared.Summary, StringComparison.Ordinal);
        Assert.Contains("X from 1.85 to 5.15.", prepared.Summary, StringComparison.Ordinal);
        // The tiny positive residual shares a screen position with zero. Report its original row, not its table index.
        var layout = FigureLayout.Create(prepared, new(1200, 800), new FixedTextMeasurer(), out var faults,
            TestContext.Current.CancellationToken);
        Assert.NotNull(layout);
        var warning = Assert.Single(faults);
        Assert.Equal(PlotDiagnosticCode.PrecisionLoss, warning.Code);
        Assert.Equal(4, warning.Row);
        Assert.Empty(SvgFile.Read(layout.Picture).Lines);
    }

    [Fact]
    public void ReferenceIsAtZeroAndPointClippingDoesNotDropRows()
    {
        var panel = Plots.Residuals([2, 5, 3], [-1, 2, 1])
            .WithX(Axis.Linear(new Range<int>(1, 4)).Reverse())
            .WithY(Axis.Linear(new Range<int>(-2, 2)).Reverse());
        var prepared = Figure.Single(panel).Prepare(Token);
        Assert.Contains("zero (horizontal rule at y = 0).", prepared.Summary, StringComparison.Ordinal);
        Assert.Equal(3, prepared.GetTable("residuals").SourceRows.Length);
        var layout = Layout(prepared);
        var drawing = SvgFile.Read(layout.Picture);
        var line = Assert.Single(drawing.Lines);
        var axes = layout.Panels[0];
        Assert.All(line, p => Assert.Equal(axes.Y!.ToPosition(0), p.Y, 0.001));
        Assert.Equal(2, drawing.Points.Length);
        Assert.True(drawing.Points[0].X > drawing.Points[1].X);
        Assert.True(drawing.Points[0].Y < drawing.Points[1].Y);
    }

    [Fact]
    public void ExactFitKeepsThePointsOnTopOfTheReference()
    {
        var panel = Plots.Residuals([2, 2], [0, 0]);
        var layout = Layout(Figure.Single(panel).Prepare(Token));
        var drawing = SvgFile.Read(layout.Picture);
        var zero = Assert.Single(drawing.Lines)[0].Y;
        Assert.Equal(2, drawing.Points.Length);
        Assert.All(drawing.Points, p => Assert.Equal(zero, p.Y, 0.001));
    }

    [Fact]
    public void IncompleteAndEmptyInputsDoNotCreateAReferenceOrLimits()
    {
        foreach (var panel in new[] { Plots.Residuals([], []), Plots.Residuals([double.NaN, 2], [1, double.NaN]) })
        {
            var prepared = Figure.Single(panel).Prepare(Token);
            Assert.True(prepared.IsEmpty);
            Assert.Null(prepared.Panels[0].X.Domain);
            Assert.Null(prepared.Panels[0].Y.Domain);
            Assert.Empty(prepared.GetTable("residuals").Values<double>("fitted"));
            Assert.Empty(SvgFile.Read(Layout(prepared).Picture).Lines);
        }
    }

    [Fact]
    public void InvalidPairsReferToTheOriginalChannelAndRow()
    {
        Assert.Throws<ArgumentNullException>("fit", () => Mark.Residuals(null!));
        Assert.Throws<ArgumentNullException>("fit", () => Plots.Residuals(null!));
        Assert.Throws<ArgumentException>("residuals", () => Plots.Residuals([1], [1, 2]));
        var panel = Plots.Residuals([double.NaN, 3, double.PositiveInfinity], [0, double.NegativeInfinity, 1]);
        Assert.False(Figure.Single(panel).TryPrepare(out _, out var faults));
        Assert.All(faults, fault => Assert.Equal(PlotDiagnosticCode.InvalidData, fault.Code));
        Assert.Contains(faults, fault => fault.Channel == "x" && fault.Row == 2);
        Assert.Contains(faults, fault => fault.Channel == "y" && fault.Row == 1);
    }

    private static PlotLayout Layout(PreparedFigure prepared)
    {
        var layout = FigureLayout.Create(prepared, new(1200, 800), new FixedTextMeasurer(), out var faults,
            TestContext.Current.CancellationToken);
        Assert.Empty(faults);
        Assert.NotNull(layout);
        return layout;
    }
}
