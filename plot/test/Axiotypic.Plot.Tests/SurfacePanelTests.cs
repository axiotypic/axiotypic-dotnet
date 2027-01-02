// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics.Tensors;
using Axiotypic.Drawing;

namespace Axiotypic.Plot.Tests;

/// <summary>Checks the settings, the tables and the text of a surface.</summary>
public class SurfacePanelTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private const double Missing = double.NaN;

    [Fact]
    public void TheTableListsEachXForTheFirstYFirst()
    {
        var prepared = Figure.Single(Make([10, 20, 30], [1, 2], [0.1, 0.2, 0.3, 0.4, 0.5, 0.6])).Prepare(Token);
        var table = prepared.GetTable("surface");

        Assert.Equal(["x", "y", "z"], table.Columns.Select(column => column.Name));
        Assert.Equal([10, 20, 30, 10, 20, 30], Values(table, 0));
        Assert.Equal([1, 1, 1, 2, 2, 2], Values(table, 1));
        Assert.Equal([0.1, 0.2, 0.3, 0.4, 0.5, 0.6], Values(table, 2));
        Assert.Empty(table.OmittedRows);
        Assert.True(prepared.TryGetTable("surface", out var same));
        Assert.Same(table, same);
    }

    [Fact]
    public void AMissingValueInsideTheGridIsInTheTableAndTheText()
    {
        var figure = Figure.Single(Make([0, 1, 2], [0, 1, 2], [1, 2, 3, 4, Missing, 6, 7, 8, 9]));
        var prepared = figure.Prepare(Token);
        Assert.Equal([4], prepared.GetTable("surface").OmittedRows);
        Assert.Contains("Surface over 3 by 3 grid positions, 1 missing.", prepared.Summary, StringComparison.Ordinal);

        // Each of the four cells has the middle as a corner.
        Assert.True(prepared.IsEmpty);
        Assert.StartsWith("No cell has a value at each corner.", prepared.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void ASurfaceIsEmptyOnlyWhenNoCellIsComplete()
    {
        Assert.False(Figure.Single(Make([0, 1, 2], [0, 1], [1, 2, Missing, 4, 5, 6])).Prepare(Token).IsEmpty);

        var empty = Figure.Single(Make([0, 1], [0, 1], [Missing, Missing, Missing, Missing]));
        Assert.True(empty.Prepare(Token).IsEmpty);
        var layout = FixedTextLayout.Create(empty.Prepare(Token));
        Assert.DoesNotContain(layout.Labels, label => label.Role == LabelRole.ZTick);
        Assert.Contains(layout.Labels, label => label.Role == LabelRole.XTick);
    }

    [Theory]
    [InlineData("panel-1")]
    [InlineData("floor")]
    public void AnotherKeyHasNoTable(string key)
    {
        var prepared = Figure.Single(Plane()).Prepare(Token);
        Assert.Throws<ArgumentException>(() => prepared.GetTable(key));
        Assert.Throws<ArgumentException>(() => prepared.GetTable("panel-1", key));
        Assert.False(prepared.TryGetTable(key, out _));
    }

    [Fact]
    public void AFigureWithASurfaceHasNoPanels()
    {
        var surface = Plane();
        var figure = Figure.Single(surface);
        Assert.Same(surface, figure.Surface);
        Assert.Empty(figure.Panels);
        Assert.Empty(figure.PanelKeys);
        Assert.Equal((1, 1), (figure.Rows, figure.Columns));
        Assert.Empty(FixedTextLayout.Create(figure.Prepare(Token)).Panels);

        Assert.Same(figure, figure.WithSharedX());
        Assert.Same(figure, figure.WithSharedY());
        Assert.Same(figure, figure.WithSharedLegend());
        Assert.Same(surface, figure.WithTitle("A plane").WithDescription("It slopes.").WithTheme(PlotTheme.Dark).Surface);
        Assert.Null(Figure.Single(Panel.Create(Mark.Points(Column.Copy([1]), Column.Copy([1])))).Surface);
    }

    [Fact]
    public void SurfacesAndTheirFiguresAreEqualWhenTheirValuesAndSettingsAre()
    {
        Assert.Equal(Plane(), Plane());
        Assert.Equal(Plane().GetHashCode(), Plane().GetHashCode());
        Assert.Equal(Figure.Single(Plane()), Figure.Single(Plane()));
        Assert.Equal(Figure.Single(Plane()).GetHashCode(), Figure.Single(Plane()).GetHashCode());

        SurfacePanel[] others =
        [
            Make([0, 1], [0, 1], [0, 1, 1, 3]),
            Make([0, 2], [0, 1], [0, 1, 1, 2]),
            Plane().WithX(Axis.Linear().WithTitle("x")),
            Plane().WithY(Axis.Linear().WithTitle("y")),
            Plane().WithZ(Axis.Linear().WithTitle("z")),
            Plane().WithView(31, 30),
            Plane().WithView(30, 31),
            Plane().WithColor(Rgba32.FromRgb(1, 2, 3)),
        ];
        foreach (var other in others)
        {
            Assert.NotEqual(Plane(), other);
            Assert.NotEqual(Figure.Single(Plane()), Figure.Single(other));
        }
    }

    [Fact]
    public void ASurfaceHasNoLayerToReplace()
    {
        var layer = Mark.Points(Column.Copy([1]), Column.Copy([1]));
        Assert.Throws<ArgumentException>(() => Figure.Single(Plane()).ReplaceLayer("surface", layer));
    }

    [Theory]
    [InlineData(double.NaN, 30)]
    [InlineData(double.PositiveInfinity, 30)]
    [InlineData(30, -0.1)]
    [InlineData(30, 90)]
    [InlineData(30, double.NaN)]
    public void AViewOutsideItsRangeIsAnArgumentError(double turn, double elevation)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Plane().WithView(turn, elevation));
    }

    [Fact]
    public void AColorMustBeOpaque()
    {
        Assert.Throws<ArgumentException>(() => Plane().WithColor(new(1, 2, 3, 254)));
    }

    [Fact]
    public void AGridWithOneRowIsAnArgumentError()
    {
        Assert.ThrowsAny<ArgumentException>(() => Make([0, 1], [0], [1, 2]));
        Assert.ThrowsAny<ArgumentException>(() => Make([0], [0, 1], [1, 2]));
    }

    [Fact]
    public void ADateOrCategoryAxisIsReportedWithItsChannel()
    {
        var surface = Plane().WithX(Axis.Utc()).WithY(Axis.Category()).WithZ(Axis.Utc());
        var error = Assert.Throws<PlotException>(() => Figure.Single(surface).Prepare(Token));
        Assert.Equal(["x", "y", "z"], error.Diagnostics.Select(problem => problem.Channel));
        Assert.All(error.Diagnostics, problem =>
        {
            Assert.Equal(PlotDiagnosticCode.AxisTypeMismatch, problem.Code);
            Assert.Null(problem.Panel);
            Assert.Null(problem.Layer);
        });
    }

    [Theory]
    [InlineData("x")]
    [InlineData("y")]
    [InlineData("z")]
    public void MinorTicksAreReportedBecauseASurfaceDoesNotDrawThem(string channel)
    {
        var axis = Axis.Linear().WithMinorTicks([0.5]);
        Func<Axis, SurfacePanel> with = channel switch
        {
            "x" => Plane().WithX,
            "y" => Plane().WithY,
            _ => Plane().WithZ,
        };
        var problem = Assert.Single(Assert.Throws<PlotException>(() => Figure.Single(with(axis)).Prepare(Token)).Diagnostics);
        Assert.Equal((PlotDiagnosticCode.AxisTypeMismatch, channel), (problem.Code, problem.Channel));
        Assert.Equal($"The {channel} axis of the surface cannot use minor ticks. Remove them.", problem.Message);
        Figure.Single(with(axis.WithMinorTicks<double>([]))).Prepare(Token);
    }

    [Fact]
    public void AValueThatALogAxisCannotPlaceIsReportedEvenOutsideFixedLimits()
    {
        var surface = Make([0, 1], [0, 1], [1, 10, 0, 100]).WithZ(Axis.Log10(new Range<double>(1, 100)));
        var problem = Assert.Single(Assert.Throws<PlotException>(() => Figure.Single(surface).Prepare(Token)).Diagnostics);
        Assert.Equal((PlotDiagnosticCode.InvalidData, "z", 2), (problem.Code, problem.Channel, problem.Row));
    }

    [Theory]
    [InlineData("x")]
    [InlineData("y")]
    [InlineData("z")]
    public void AValueThatALogAxisCannotPlaceIsReportedWithAutomaticLimits(string channel)
    {
        // The first position and the first value are 0, which has no logarithm.
        var surface = channel switch
        {
            "x" => Plane().WithX(Axis.Log10().WithMargin(0.1)),
            "y" => Plane().WithY(Axis.Log10().WithMargin(0.1)),
            _ => Plane().WithZ(Axis.Log10()),
        };
        var figure = Figure.Single(surface);
        Assert.False(figure.TryPrepare(out var prepared, out var diagnostics));
        Assert.Null(prepared);
        var problem = Assert.Single(diagnostics);
        Assert.Equal((PlotDiagnosticCode.InvalidData, channel, channel == "z" ? 0 : null), (problem.Code, problem.Channel, problem.Row));
        Assert.Contains(problem.Message, figure.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheAutomaticLimitsHaveAMarginOnlyForTheValues()
    {
        var surface = Figure.Single(Make([0, 2], [3, 5], [0, 50, 50, 100])).Prepare(Token).Surface!;
        Assert.Equal("0 to 2", surface.X.Domain!.Describe());
        Assert.Equal("3 to 5", surface.Y.Domain!.Describe());
        Assert.Equal("-5 to 105", surface.Z.Domain!.Describe());
    }

    // The numbers of digits are the design's. The text was written by hand.
    [Theory]
    [InlineData(1, 2, "Lowest value 1.000 at x 0 and y 0. Highest value 2.000 at x 1 and y 0.")]
    [InlineData(-12347, 0, "Lowest value -1.235E+04 at x 0 and y 0. Highest value 0 at x 1 and y 0.")]
    [InlineData(0.00001234, 1234, "Lowest value 1.234E-05 at x 0 and y 0. Highest value 1234 at x 1 and y 0.")]
    [InlineData(1.00001, 1.00002, "Lowest value 1.00001 at x 0 and y 0. Highest value 1.00002 at x 1 and y 0.")]
    [InlineData(9.9996, 12, "Lowest value 10.00 at x 0 and y 0. Highest value 12.00 at x 1 and y 0.")]
    public void TheTextGivesFourSignificantDigitsOrEnoughToTellTheEndsApart(double low, double high, string expected)
    {
        var middle = low + ((high - low) / 2);
        var summary = Figure.Single(Make([0, 1], [0, 1], [low, high, middle, middle])).Prepare(Token).Summary;
        Assert.EndsWith(expected, summary, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTextListsTenPositionsAndCountsTheRest()
    {
        double[] x = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11];
        var values = new double[24];
        values.AsSpan(12).Fill(5);
        var summary = Figure.Single(Make(x, [0, 1], values)).Prepare(Token).Summary;
        Assert.Contains("Highest value 5.000 at x 0 and y 1; x 1 and y 1;", summary, StringComparison.Ordinal);
        Assert.EndsWith("x 9 and y 1; and 2 more positions.", summary, StringComparison.Ordinal);
    }

    [Fact]
    public void AFlatSurfaceHasOneValue()
    {
        Assert.EndsWith(" Every value is 7.000.", Figure.Single(Make([0, 1], [0, 1], [7, 7, 7, 7])).Prepare(Token).Summary, StringComparison.Ordinal);
    }

    private static SurfacePanel Plane() => Make([0, 1], [0, 1], [0, 1, 1, 2]);

    private static SurfacePanel Make(double[] x, double[] y, double[] values) =>
        Plots.Surface(x, y, new ReadOnlyTensorSpan<double>(values, [y.Length, x.Length], []));

    private static ImmutableArray<double> Values(PreparedTable table, int column) =>
        ((PreparedColumn<double>)table.Columns[column]).Values.Values;
}
