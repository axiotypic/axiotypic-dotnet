// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;
using Axiotypic.Numerics;

namespace Axiotypic.Plot.Tests;

public class StepTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(StepPosition.Start, false)]
    [InlineData(StepPosition.Start, true)]
    [InlineData(StepPosition.End, false)]
    [InlineData(StepPosition.End, true)]
    public void TheChangeFollowsDataOrderEvenOnReversedAxes(StepPosition position, bool reverse)
    {
        var layer = Mark.Step([0, 2, 5], [1, 3, 2], position).WithLineWidth(3).WithColor(Colors.Blue);
        var x = Axis.Linear(new Range<int>(-1, 6));
        var y = Axis.Linear(new Range<int>(0, 4));
        var panel = Panel.Create(layer).WithX(reverse ? x.Reverse() : x).WithY(reverse ? y.Reverse() : y);
        var prepared = Figure.Single(panel).Prepare(Token);
        var table = prepared.GetTable("layer-1");
        Assert.Equal([0, 2, 5], table.Values<int>("x"));
        Assert.Equal([1, 3, 2], table.Values<int>("y"));
        var layout = Layout(prepared);
        Assert.Equal("#0000ff", Assert.Single(SvgFile.Read(layout.Picture).Colors));
        Assert.Contains("stroke-width=\"3\"", SvgFile.Write(layout.Picture), StringComparison.Ordinal);
        if (position == StepPosition.Start)
        {
            Assert.Contains("changes at interval start", prepared.Summary, StringComparison.Ordinal);
            CheckPath(layout, (0, 1), (0, 3), (2, 3), (2, 2), (5, 2));
        }
        else
        {
            Assert.Contains("changes at interval end", prepared.Summary, StringComparison.Ordinal);
            CheckPath(layout, (0, 1), (2, 1), (2, 3), (5, 3), (5, 2));
        }
    }

    [Fact]
    public void GapsKeepIsolatedPointsAndRepeatedHeightsHaveNoJump()
    {
        var x = Column.FromNullable<int>([0, 1, 2, 3, null, 5]);
        var y = Column.FromNullable<int>([1, 1, null, 3, 99, 2]);
        var layer = Mark.Step(x, y, StepPosition.Start);
        Assert.Equal(layer, FSharp.Mark.stepColumns(StepPosition.Start, x, y));
        var prepared = Figure.Single(Panel.Create(layer)).Prepare(Token);
        var table = prepared.GetTable("layer-1");
        Assert.Equal([2, 4], table.OmittedRows);
        Assert.Equal([0, 1, 3, 5], table.SourceRows.Select(rows => Assert.Single(rows)));
        Assert.Equal([1, 1, 3, 2], table.Values<int>("y"));
        Assert.Contains("4 observations, 2 omitted.", prepared.Summary, StringComparison.Ordinal);
        var lines = SvgFile.Read(Layout(prepared).Picture).Lines;
        Assert.Equal(3, lines.Length);
        Assert.Equal(2, lines[0].Length);
        Assert.Equal(lines[0][0].Y, lines[0][1].Y);
        Assert.Equal(lines[1][0], lines[1][1]);
        Assert.Equal(lines[2][0], lines[2][1]);
    }

    [Fact]
    public void AFlatStepRemainsVisibleWhenItsPositionsCoincideOnThePage()
    {
        var panel = Plots.Step([0, 1, 2], [double.NaN, 1, 1], StepPosition.End)
            .WithX(Axis.Linear(new Range<double>(-1e30, 1e30)));
        var layout = FigureLayout.Create(Figure.Single(panel).Prepare(Token), new(1200, 800), new FixedTextMeasurer(),
            out var diagnostics, TestContext.Current.CancellationToken);
        Assert.NotNull(layout);
        var warning = Assert.Single(diagnostics);
        Assert.Equal(PlotDiagnosticCode.PrecisionLoss, warning.Code);
        Assert.Equal("x", warning.Channel);
        Assert.Equal(2, warning.Row);
        var line = Assert.Single(SvgFile.Read(layout.Picture).Lines);
        Assert.Equal(line[0], line[1]);
    }

    [Theory]
    [InlineData(StepPosition.Start)]
    [InlineData(StepPosition.End)]
    public void PrecisionLossOnAJumpUsesTheOriginalRowAfterAGap(StepPosition position)
    {
        var panel = Plots.Step([0, 1, 2, 3], [1, double.NaN, 0, double.Epsilon], position);
        var layout = FigureLayout.Create(Figure.Single(panel).Prepare(Token), new(1200, 800), new FixedTextMeasurer(),
            out var diagnostics, TestContext.Current.CancellationToken);
        Assert.NotNull(layout);
        var warning = Assert.Single(diagnostics);
        Assert.Equal(PlotDiagnosticCode.PrecisionLoss, warning.Code);
        Assert.Equal("y", warning.Channel);
        Assert.Equal(3, warning.Row);
    }

    [Fact]
    public void AVisibleLegSurvivesEvenWhenBothObservationsAreOutside()
    {
        var x = Axis.Linear(new Range<int>(1, 3)).Reverse();
        var y = Axis.Linear(new Range<int>(1, 3)).Reverse();
        var horizontal = Plots.Step([-double.MaxValue, double.MaxValue], [2, 4], StepPosition.End);
        CheckPath(Layout(Figure.Single(horizontal.WithX(x).WithY(y)).Prepare(Token)), (1, 2), (3, 2));
        var vertical = Plots.Step([2, 4], [-double.MaxValue, double.MaxValue], StepPosition.Start);
        CheckPath(Layout(Figure.Single(vertical.WithX(x).WithY(y)).Prepare(Token)), (2, 1), (2, 3));
        var outside = Plots.Step([0, 4], [0, 4], StepPosition.End);
        Assert.Empty(SvgFile.Read(Layout(Figure.Single(outside.WithX(x).WithY(y)).Prepare(Token)).Picture).Lines);
    }

    [Fact]
    public void AnExcursionAboveThePanelLeavesNoStrokeAlongTheLimit()
    {
        var panel = Plots.Step([0, 1, 2, 3], [1, 4, 1, 2], StepPosition.End).WithY(Axis.Linear(new Range<int>(0, 3)));
        var layout = Layout(Figure.Single(panel).Prepare(Token));
        var lines = SvgFile.Read(layout.Picture).Lines;
        Assert.Equal(2, lines.Length);
        Assert.Equal(3, lines[0].Length);
        Assert.Equal(4, lines[1].Length);
        Assert.Equal(lines[0][^1].Y, lines[1][0].Y);
        Assert.True(lines[0][^1].X < lines[1][0].X);
    }

    [Fact]
    public void ExactPositionsAndUtcInstantsDetermineTheOrder()
    {
        const long first = 1L << 53;
        long[] positions = [first, first + 1, first + 2];
        var panel = Plots.Step(positions, [1, 3, 2], StepPosition.End);
        positions[1] = first;
        var prepared = Figure.Single(panel).Prepare(Token);
        Assert.Equal([first, first + 1, first + 2], prepared.GetTable("layer-1").Values<long>("x"));
        var line = Assert.Single(SvgFile.Read(Layout(prepared).Picture).Lines);
        Assert.True(line[0].X < line[1].X && line[1].X < line[^1].X);

        var start = DateTimeOffset.UnixEpoch;
        var utc = Plots.Step([start, start.AddDays(1)], [0, 1], StepPosition.Start).WithX(Axis.Utc());
        Assert.Equal(3, Assert.Single(SvgFile.Read(Layout(Figure.Single(utc).Prepare(Token)).Picture).Lines).Length);
        var repeat = Plots.Step([start, start.ToOffset(TimeSpan.FromHours(1))], [0, 1], StepPosition.End);
        Assert.False(Figure.Single(repeat.WithX(Axis.Utc())).TryPrepare(out _, out var diagnostics));
        Assert.Equal(1, Assert.Single(diagnostics).Row);
    }

    [Fact]
    public void EmptyInputsAndInvalidStepsAreDistinct()
    {
        Assert.True(Figure.Single(Plots.Step(Array.Empty<int>(), Array.Empty<int>(), StepPosition.Start)).Prepare(Token).IsEmpty);
        Assert.Throws<ArgumentOutOfRangeException>("position", () => Mark.Step([0], [1], (StepPosition)99));
        Assert.Throws<ArgumentException>("y", () => Mark.Step([0, 1], [1], StepPosition.End));
        var decreasing = Plots.Step([2, 3, 1], [1, double.NaN, 2], StepPosition.End);
        Assert.False(Figure.Single(decreasing).TryPrepare(out _, out var diagnostics));
        var fault = Assert.Single(diagnostics);
        Assert.Equal(PlotDiagnosticCode.InvalidData, fault.Code);
        Assert.Equal("x", fault.Channel);
        Assert.Equal(2, fault.Row);
        var categories = Plots.Step(["a", "b"], [1, 2], StepPosition.End);
        Assert.False(Figure.Single(categories).TryPrepare(out _, out diagnostics));
        Assert.Equal(PlotDiagnosticCode.AxisTypeMismatch, Assert.Single(diagnostics).Code);
    }

    private static void CheckPath(PlotLayout layout, params (double X, double Y)[] expected)
    {
        var axes = Assert.Single(layout.Panels);
        var line = Assert.Single(SvgFile.Read(layout.Picture).Lines);
        Assert.Equal(expected.Length, line.Length);
        for (var i = 0; i < line.Length; i++)
        {
            Assert.Equal(axes.X!.ToPosition(expected[i].X), line[i].X, 0.001);
            Assert.Equal(axes.Y!.ToPosition(expected[i].Y), line[i].Y, 0.001);
        }
    }

    private static PlotLayout Layout(PreparedFigure prepared)
    {
        var layout = FigureLayout.Create(prepared, new(1200, 800), new FixedTextMeasurer(),
            out var diagnostics, TestContext.Current.CancellationToken);
        Assert.NotNull(layout);
        Assert.Empty(diagnostics);
        return layout;
    }
}
