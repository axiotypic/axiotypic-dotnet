// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;

namespace Axiotypic.Plot.Tests;

/// <summary>Checks the calls that give points a color scale, and what preparation makes of them.</summary>
public class ColorScaleTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly Range<int> _ten = new(0, 10);

    [Fact]
    public void ColorsChangeNoPositionAndNoLimit()
    {
        var plain = Panel.Create(Points([1, 2, 3], [4, 6, 5]));
        var colored = Panel.Create(Points([1, 2, 3], [4, 6, 5]).WithColorValues([1000, -1000, 0]));

        var (before, after) = (Prepare(plain).Panels[0], Prepare(colored).Panels[0]);
        Assert.Equal((before.X.Domain!.Describe(), before.Y.Domain!.Describe()), (after.X.Domain!.Describe(), after.Y.Domain!.Describe()));
        Assert.Equal("-1000 to 1000", after.ColorBar!.Scale!.Limits.Describe());

        // The other way round, the limits of an axis hide a point and do not change the colors.
        var narrow = Prepare(colored.WithX(Axis.Linear(new Range<int>(2, 3)))).Panels[0];
        Assert.Equal("-1000 to 1000", narrow.ColorBar!.Scale!.Limits.Describe());
    }

    [Fact]
    public void ARowKeepsItsNumberWhenOtherRowsHaveNoPosition()
    {
        double[] x = [0, double.NaN, 2, 3];
        double?[] values = [10, 99, null, 40];
        var figure = Figure.Single(Panel.Create(Points(x, [1.0, 2, 3, 4]).WithColorValues(Column.FromNullable(values)).WithKey("readings")));

        var prepared = figure.Prepare(Token);
        var table = prepared.GetTable("readings");
        Assert.Equal(["x", "y", "color"], table.Columns.Select(column => column.Name));
        Assert.Equal([0, 2, 3], table.SourceRows.Select(rows => rows.Single()));
        Assert.Equal([1], table.OmittedRows);
        var colors = table.Values<double>("color");
        Assert.Equal((10, 40), (colors[0], colors[2]));
        Assert.Equal([true, false, true], table.Present("color"));
        Assert.Equal([true, true, true], table.Present("x"));
        Assert.Equal(["10", "NaN", "40"], table.ExactValues("color"));
        Assert.Equal("name", Assert.Throws<ArgumentNullException>(() => table.Present(null!)).ParamName);
        Assert.Equal("name", Assert.Throws<ArgumentException>(() => table.Present("size")).ParamName);
        Assert.Equal(
            "X from -0.15 to 3.15. Y from 0.85 to 4.15. Colors show values from 10 to 40, in order from low to high. "
            + "readings (points colored by value), 3 rows, 1 without a color value.",
            prepared.Summary);
    }

    [Fact]
    public void TheArraysAreCopied()
    {
        int[] values = [0, 10];
        var layer = Points([0, 1], [0, 1]).WithColorValues(values);
        values[0] = 500;

        Assert.Equal(Points([0, 1], [0, 1]).WithColorValues([0, 10]), layer);
        Assert.Equal("0 to 10", Prepare(Panel.Create(layer)).Panels[0].ColorBar!.Scale!.Limits.Describe());
    }

    [Fact]
    public void AReplacedLayerTakesItsNumbersWithIt()
    {
        var first = Figure.Single(Panel.Create(Points([0, 1], [0, 1]).WithColorValues([0, 10]).WithKey("a")));
        var second = first.ReplaceLayer("a", Points([5, 6, 7], [0, 1, 2]).WithColorValues([3, 1, 2]));
        var plain = first.ReplaceLayer("a", Points([5, 6], [0, 1]));

        Assert.Equal([3, 1, 2], second.Prepare(Token).GetTable("a").Values<int>("color").ToArray());
        Assert.Equal([0, 10], first.Prepare(Token).GetTable("a").Values<int>("color").ToArray());
        Assert.Null(plain.Prepare(Token).Panels[0].ColorBar);
    }

    [Fact]
    public void OnlyPointsTakeOneNumberPerRow()
    {
        var points = Points([0, 1], [0, 1]);

        Assert.Equal("values", Assert.Throws<ArgumentException>(() => points.WithColorValues([1, 2, 3])).ParamName);
        Assert.Equal("values", Assert.Throws<ArgumentNullException>(() => points.WithColorValues<int>((int[])null!)).ParamName);
        Assert.Equal("values", Assert.Throws<ArgumentNullException>(() => points.WithColorValues((Column<int>)null!)).ParamName);
        Layer[] others = [Mark.Line([0, 1], [0, 1]), Mark.Bars([0, 1], [0, 1]), Mark.Residuals([0, 1], [0, 1]), Mark.RuleX(1)];
        Assert.All(others, other => Assert.Throws<InvalidOperationException>(() => other.WithColorValues([1, 2])));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFixedColorConflictsWithColorValuesInEitherOrder(bool colorFirst)
    {
        var points = Points([0, 1], [0, 1]).WithKey("a");
        var layer = colorFirst
            ? points.WithColor(Colors.Black).WithColorValues([1, 2])
            : points.WithColorValues([1, 2]).WithColor(Colors.Black);

        var problem = Assert.Single(Problems(Figure.Single(Panel.Create(layer))));
        Assert.Equal((PlotDiagnosticCode.InvalidData, "panel-1", "a", "color"), (problem.Code, problem.Panel, problem.Layer, problem.Channel));
        Assert.Equal("Layer 'a' has a fixed color and color values. Use only one of Layer.WithColor and Layer.WithColorValues.", problem.Message);
    }

    [Fact]
    public void AScaleRejectsSettingsThatCannotWork()
    {
        Assert.Equal("domain", Assert.Throws<ArgumentException>(() => ColorScale.LowToHigh(default(Range<int>))).ParamName);
        Assert.Equal("domain", Assert.Throws<ArgumentException>(() => ColorScale.LowToHigh(new Range<double>(0, double.PositiveInfinity))).ParamName);
        Assert.Equal("domain", Assert.Throws<ArgumentException>(() => ColorScale.Around(0, default(Range<int>))).ParamName);
        Assert.Equal("middle", Assert.Throws<ArgumentException>(() => ColorScale.Around(double.NaN)).ParamName);
        Assert.Equal("middle", Assert.Throws<ArgumentException>(() => ColorScale.Around(double.NaN, new Range<double>(0, 1))).ParamName);
        Assert.Equal("title", Assert.Throws<ArgumentNullException>(() => ColorScale.LowToHigh().WithTitle(null!)).ParamName);
        Assert.Equal("label", Assert.Throws<ArgumentException>(() => ColorScale.LowToHigh().WithMissingLabel(" ")).ParamName);
        Assert.Equal("scale", Assert.Throws<ArgumentNullException>(() => Panel.Create().WithColorScale(null!)).ParamName);
    }

    [Fact]
    public void LimitsThatLeaveOutTheMiddleAreReported()
    {
        var panel = Panel.Create(Points([0, 1], [0, 1]).WithColorValues([1, 2])).WithColorScale(ColorScale.Around(0, new Range<int>(1, 5)));

        var problem = Assert.Single(Problems(Figure.Single(panel)));
        Assert.Equal((PlotDiagnosticCode.InvalidData, "color"), (problem.Code, problem.Channel));
        Assert.Equal("The limits 1 to 5 of the color scale of panel 'panel-1' leave out its middle value 0.", problem.Message);
    }

    [Fact]
    public void LimitsAreCheckedOnlyWhereTheScaleIsUsed()
    {
        var unused = Panel.Create(Points([0, 1], [0, 1])).WithColorScale(ColorScale.Around(0, new Range<int>(1, 2)));
        var colored = Panel.Create(Points([0, 1], [0, 1]).WithColorValues([0, 1]));

        Assert.Empty(Problems(Figure.Single(unused)));
        Assert.Empty(Problems(Figure.Grid(1, 2, unused, colored)));
        Assert.Empty(Problems(Figure.Grid(1, 2, unused, unused).WithSharedColorScale()));

        // The other panel takes these limits.
        var fault = Assert.Single(Problems(Figure.Grid(1, 2, unused, colored).WithSharedColorScale()));
        Assert.Equal((PlotDiagnosticCode.InvalidData, "panel-1", "color"), (fault.Code, fault.Panel, fault.Channel));
    }

    [Fact]
    public void TheSummaryNeverPutsTheMiddleAtTheWrongLimit()
    {
        // The double is a little above the decimal.
        const string above = "0.1000000000000000055511151231257827021181583404541015625";
        Check(Column.Copy([0.1m, 0.1m]), ColorScale.Around(0.1), $"from 0.1 to {above}, with the middle color at {above}.");
        Check(Column.Copy([0.1, 0.1]), ColorScale.Around(0.1m), $"from 0.1 to {above}, with the middle color at 0.1.");

        // Here the middle is just inside the limits.
        Check(Column.Copy([0.1m, 1m]), ColorScale.Around(0.1), $"from 0.1 to 1, with the middle color at {above}.");
        Check(Column.Copy([0.1, 1]), ColorScale.Around(0.1), "from 0.1 to 1, with the middle color at 0.1.");

        // The limits around a constant reach beyond the largest double.
        Assert.Contains(
            "with the middle color at 1.7976931348623157E+308",
            Prepare(Panel.Create(Points([0, 1], [0, 1]).WithColorValues([double.MaxValue, double.MaxValue]))
                .WithColorScale(ColorScale.Around(double.MaxValue))).Summary,
            StringComparison.Ordinal);

        static void Check<T>(Column<T> values, ColorScale scale, string expected)
            where T : notnull =>
            Assert.Contains($"Colors show values {expected}", Prepare(Panel.Create(Points([0, 1], [0, 1]).WithColorValues(values)).WithColorScale(scale)).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void TextAndInfiniteNumbersAreReportedForTheColorChannel()
    {
        var points = Points([0, 1], [0, 1]).WithKey("a");
        foreach (var layer in new[] { points.WithColorValues(["low", "high"]), points.WithColorValues([1, double.NegativeInfinity]) })
        {
            var problem = Assert.Single(Problems(Figure.Single(Panel.Create(layer))));
            Assert.Equal(("panel-1", "a", "color"), (problem.Panel, problem.Layer, problem.Channel));
        }
    }

    [Fact]
    public void TheTitleComesFromTheColumnUnlessTheCallerSetsIt()
    {
        var series = new Series<double>([1, 2]).WithName("moisture");
        var panel = Panel.Create(Points([0, 1], [0, 1]).WithColorValues(Column.FromSeries(series)));

        Assert.Contains("Colors show moisture from 1 to 2, in order from low to high.", Prepare(panel).Summary, StringComparison.Ordinal);
        Assert.Contains("Colors show Water from 1 to 2", Summary(ColorScale.LowToHigh().WithTitle("Water")), StringComparison.Ordinal);
        Assert.Contains("Colors show values from 1 to 2", Summary(ColorScale.LowToHigh().WithTitle("")), StringComparison.Ordinal);

        string Summary(ColorScale scale) => Prepare(panel.WithColorScale(scale)).Summary;
    }

    [Fact]
    public void TheSummaryCountsNumbersOutsideTheLimits()
    {
        var panel = Panel.Create(Points([0, 1, 2, 3], [0, 1, 2, 3]).WithColorValues([-3, 5, 11, 12]).WithKey("a"))
            .WithColorScale(ColorScale.Around(5, _ten));

        Assert.Contains(
            "Colors show values from 0 to 10, with the middle color at 5. "
            + "a (points colored by value), 4 rows, 1 below the color limits, 2 above the color limits.",
            Prepare(panel).Summary,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("middle", "middle value")]
    [InlineData("kind", "middle value")]
    [InlineData("limits", "limits")]
    [InlineData("title", "title")]
    [InlineData("missing", "label for missing values")]
    public void PanelsWithOneBarMustAgree(string setting, string expected)
    {
        var (first, second) = setting switch
        {
            "middle" => (ColorScale.Around(0), ColorScale.Around(1)),
            "kind" => (ColorScale.Around(0), ColorScale.LowToHigh()),
            "limits" => (ColorScale.LowToHigh(_ten), ColorScale.LowToHigh(new Range<int>(0, 11))),
            "title" => (ColorScale.LowToHigh().WithTitle("A"), ColorScale.LowToHigh().WithTitle("B")),
            _ => (ColorScale.LowToHigh().WithMissingLabel("A"), ColorScale.LowToHigh().WithMissingLabel("B")),
        };
        var panel = Panel.Create(Points([0, 1], [0, 1]).WithColorValues([0, 10]));
        var figure = Figure.Grid(1, 2, panel.WithColorScale(first), panel.WithColorScale(second));

        Assert.Empty(Problems(figure));
        var problem = Assert.Single(Problems(figure.WithSharedColorScale()));
        Assert.Equal((PlotDiagnosticCode.InvalidData, "color"), (problem.Code, problem.Channel));
        Assert.Contains(expected, problem.Message, StringComparison.Ordinal);
        Assert.Contains("panel-1", problem.Message, StringComparison.Ordinal);
        Assert.Contains("panel-2", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void APanelWithoutNumbersCanSetTheSharedScale()
    {
        var colored = Panel.Create(Points([0, 1], [0, 1]).WithColorValues([2, 3]));
        var line = Plots.Line([0, 1], [0, 1]).WithColorScale(ColorScale.LowToHigh(_ten));
        var prepared = Figure.Grid(1, 2, colored, line).WithSharedColorScale().Prepare(Token);

        Assert.Equal("0 to 10", prepared.Panels[0].ColorBar!.Scale!.Limits.Describe());
        Assert.Null(prepared.Panels[1].ColorBar);
    }

    [Fact]
    public void ASeriesInASharedLegendIsColoredByValueInEveryPanelOrInNone()
    {
        var points = Points([0, 1], [0, 1]).WithTitle("Readings");
        var colored = points.WithColorValues([1, 2]);

        Assert.Empty(Problems(Legend(colored, colored)));
        Assert.Equal(PlotDiagnosticCode.InvalidData, Assert.Single(Problems(Legend(colored, points))).Code);

        static Figure Legend(Layer first, Layer second) => Figure.Grid(1, 2, Panel.Create(first), Panel.Create(second)).WithSharedLegend();
    }

    [Fact]
    public void EqualityCoversTheNumbersAndTheScale()
    {
        var layer = Points([0, 1], [0, 1]);
        var panel = Panel.Create(layer.WithColorValues([1, 2]));
        Figure[] figures =
        [
            Figure.Single(Panel.Create(layer)),
            Figure.Single(panel),
            Figure.Single(Panel.Create(layer.WithColorValues([1, 3]))),
            Figure.Single(Panel.Create(layer.WithColorValues([1.0, 2]))),
            Figure.Single(panel.WithColorScale(ColorScale.Around(0))),
            Figure.Single(panel.WithColorScale(ColorScale.Around(1))),
            Figure.Single(panel.WithColorScale(ColorScale.LowToHigh(_ten))),
            Figure.Single(panel.WithColorScale(ColorScale.LowToHigh(new Range<double>(0, 10)))),
            Figure.Single(panel.WithColorScale(ColorScale.LowToHigh().WithTitle("A"))),
            Figure.Single(panel.WithColorScale(ColorScale.LowToHigh().WithMissingLabel("A"))),
            Figure.Grid(1, 2, panel, panel),
            Figure.Grid(1, 2, panel, panel).WithSharedColorScale(),
        ];

        Assert.Equal(figures.Length, figures.Distinct().Count());
        Assert.Equal(figures[1], Figure.Single(Panel.Create(Points([0, 1], [0, 1]).WithColorValues([1, 2]))));
        Assert.Equal(figures[10], figures[11].WithSharedColorScale(false));
        Assert.Equal(
            ColorScale.Around(0, _ten).WithTitle("A").WithMissingLabel("B").GetHashCode(),
            ColorScale.Around(0, new Range<int>(0, 10)).WithMissingLabel("B").WithTitle("A").GetHashCode());
    }

    [Fact]
    public void SettingsOnOtherLayersKeepTheNumbers()
    {
        // Each of these makes a new layer, panel or figure, which must carry the color values along.
        var layer = Points([0, 1], [0, 1]).WithColorValues([1, 2]).WithTitle("A").WithKey("a").WithOpacity(0.5)
            .WithMarker(MarkerShape.Square).WithMarkerSize(9);
        var panel = Panel.Create(layer).WithColorScale(ColorScale.Around(0)).Add(Mark.RuleX(1)).ReplaceLayer("layer-2", Mark.RuleX(2))
            .WithX(Axis.Linear()).WithY(Axis.Linear()).WithBarLayout(BarLayout.Overlay).WithEqualUnits();
        var figure = Figure.Grid(1, 2, panel, panel).WithSharedColorScale().WithSharedX().WithSharedY().WithSharedLegend()
            .WithTitle("T").WithTheme(PlotTheme.Dark);

        var prepared = figure.Prepare(Token);
        Assert.Equal([1, 2], prepared.GetTable("panel-2", "a").Values<int>("color").ToArray());
        Assert.Equal("0", prepared.SharedColorBar!.MiddleText);
    }

    private static Layer Points<TX, TY>(TX[] x, TY[] y)
        where TX : notnull
        where TY : notnull => Mark.Points(Column.Copy(x), Column.Copy(y));

    private static PreparedFigure Prepare(Panel panel) => Figure.Single(panel).Prepare();

    private static ImmutableArray<PlotDiagnostic> Problems(Figure figure)
    {
        return figure.TryPrepare(out _, out var problems) ? [] : problems;
    }
}
