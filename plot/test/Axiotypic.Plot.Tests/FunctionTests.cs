// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Plot.Tests;

public class FunctionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void SnapshotCallsInOrderOnceEvenWhenReused()
    {
        var calls = new List<double>();
        var offset = 1;
        var layer = Mark.Function(x =>
        {
            calls.Add(x);
            return x + offset;
        }, new(-1, 1), 5).WithLineWidth(3);
        Assert.Equal([-1.0, -0.5, 0, 0.5, 1], calls);
        offset = 20;
        var figure = Figure.Single(Panel.Create(layer));
        var prepared = figure.Prepare(Token);
        var table = prepared.GetTable("layer-1");
        Assert.Equal(["x", "y"], table.Names);
        Assert.Equal(calls, table.Values<double>("x"));
        Assert.Equal([0.0, 0.5, 1, 1.5, 2], table.Values<double>("y"));
        Assert.Empty(table.SourceRows);
        Assert.Empty(table.OmittedRows);
        Assert.Equal(SvgFile.Write(Layout(prepared).Picture), SvgFile.Write(Layout(figure.Prepare(Token)).Picture));
        Assert.Equal(5, calls.Count);
    }

    [Fact]
    public void WideGridAndSignedZeroEndpointsSurviveInterpolation()
    {
        var panel = Plots.Function(x => x, new(double.MinValue, double.MaxValue), 5);
        var table = Figure.Single(panel).Prepare(Token).GetTable("layer-1");
        Assert.Equal([double.MinValue, double.MinValue / 2, 0, double.MaxValue / 2, double.MaxValue], table.Values<double>("x"));

        var negativeZero = Plots.Function(x => x, new(-0.0, double.Epsilon), 2);
        var tiny = Figure.Single(negativeZero).Prepare(Token).GetTable("layer-1");
        Assert.True(double.IsNegative(tiny.Values<double>("x")[0]));
        Assert.Equal(double.Epsilon, tiny.Values<double>("y")[1]);
    }

    [Fact]
    public void InvalidGridFailsBeforeAnyUserCodeRuns()
    {
        var calls = 0;
        double Count(double x)
        {
            calls++;
            return x;
        }

        Assert.Throws<ArgumentNullException>("function", () => Mark.Function(null!, new(0, 1), 2));
        Assert.Throws<ArgumentException>("domain", () => Mark.Function(Count, default, 2));
        Assert.Throws<ArgumentException>("domain", () => Mark.Function(Count, new(1, 1), 2));
        Assert.Throws<ArgumentException>("domain", () => Mark.Function(Count, new(0, double.PositiveInfinity), 2));
        Assert.Throws<ArgumentOutOfRangeException>("sampleCount", () => Mark.Function(Count, new(0, 1), 1));
        Assert.Throws<ArgumentOutOfRangeException>("sampleCount", () => Mark.Function(Count, new(0, 1), int.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>("sampleCount", () => Mark.Function(Count, new(1, Math.BitIncrement(1)), 3));
        Assert.Equal(0, calls);
    }

    [Fact]
    public void CallbackExceptionsPropagateAtConstruction()
    {
        var failure = new ArithmeticException();
        Assert.Same(failure, Assert.Throws<ArithmeticException>(() => Plots.Function(_ => throw failure, new(0, 1), 3)));
    }

    [Fact]
    public void NonfiniteSamplesSplitThePathAndKeepTheirGridPositions()
    {
        var panel = Plots.Function(x => 1 / x, new(-2, 2), 5);
        var prepared = Figure.Single(panel).Prepare(Token);
        var table = prepared.GetTable("layer-1");
        Assert.Equal([-2.0, -1, 0, 1, 2], table.Values<double>("x"));
        Assert.Equal(["-0.5", "-1", "NaN", "1", "0.5"], table.ExactValues("y"));
        Assert.True(double.IsNaN(table.Values<double>("y")[2]));
        Assert.Equal([2], table.OmittedRows);
        Assert.Contains("5 samples, 1 nonfinite", prepared.Summary, StringComparison.Ordinal);
        var layout = Layout(prepared);
        var parts = SvgFile.Read(layout.Picture).Lines;
        Assert.Equal(2, parts.Length);
        Assert.All(parts, part => Assert.Equal(2, part.Length));
        var origin = layout.Panels[0].X!.ToPosition(0);
        Assert.All(parts[0], point => Assert.True(point.X < origin));
        Assert.All(parts[1], point => Assert.True(point.X > origin));
    }

    [Fact]
    public void IsolatedSampleUsesTheFullDomainAndAllMissingHasNoHeight()
    {
        var panel = Plots.Function(x => x == 1 ? 2 : double.NaN, new(0, 2), 3);
        var prepared = Figure.Single(panel).Prepare(Token);
        Assert.Equal([0, 2], prepared.GetTable("layer-1").OmittedRows);
        Assert.Contains("X from -0.1 to 2.1.", prepared.Summary, StringComparison.Ordinal);
        var dot = Assert.Single(SvgFile.Read(Layout(prepared).Picture).Lines);
        Assert.Equal(dot[0], dot[1]);

        var missing = Figure.Single(Plots.Function(_ => double.NegativeInfinity, new(0, 3), 4)).Prepare(Token);
        Assert.True(missing.IsEmpty);
        Assert.Null(missing.Panels[0].Y.Domain);
        Assert.Equal([0, 1, 2, 3], missing.GetTable("layer-1").OmittedRows);
        Assert.Empty(SvgFile.Read(Layout(missing).Picture).Lines);
    }

    [Fact]
    public void AReversedWindowClipsTheLineWithoutResampling()
    {
        var axis = Axis.Linear(new Range<double>(-0.5, 0.5)).Reverse();
        var panel = Plots.Function(x => x, new(-1, 1), 2).WithX(axis).WithY(axis);
        var layout = Layout(Figure.Single(panel).Prepare(Token));
        var line = Assert.Single(SvgFile.Read(layout.Picture).Lines);
        var area = layout.Panels[0].PlotArea;
        Assert.Equal(area.Right, line[0].X, 0.001);
        Assert.Equal(area.Y, line[0].Y, 0.001);
        Assert.Equal(area.X, line[1].X, 0.001);
        Assert.Equal(area.Bottom, line[1].Y, 0.001);
    }

    [Fact]
    public void DistributionUpperTailRetainsSmallProbabilities()
    {
        var normal = NormalDistribution.Standard;
        var panel = Plots.Function(normal.UpperProbability, new(8, 10), 3);
        var probabilities = Figure.Single(panel).Prepare(Token).GetTable("layer-1").Values<double>("y");
        Assert.Equal(normal.UpperProbability(10), probabilities[2]);
        Assert.True(probabilities[2] > 0);
        Assert.Equal(1, normal.CumulativeProbability(10));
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
