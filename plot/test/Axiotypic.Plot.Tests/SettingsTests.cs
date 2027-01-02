// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Reflection;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Numerics;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Plot.Tests;

/// <summary>Checks that a helper can read what the caller set on a figure and its parts, and reuse it.</summary>
public class SettingsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly int[] _x = [1, 10, 100];
    private static readonly double[] _y = [2, 5, 3];

    [Fact]
    public void AddingGridLinesToALogarithmicAxisKeepsItsOtherSettings()
    {
        var axis = Axis.Log10(new Range<int>(1, 1000)).WithTicks([1, 30, 1000], ["low", "middle", "high"]).WithMinorTicks([3, 300])
            .WithTitle("Dose").Reverse();
        var panel = Plots.Points(_x, _y).WithX(axis);
        var figure = Figure.Single(panel);

        var updated = AddGridLines(panel);

        var result = Assert.IsType<Axis>(updated.X);
        Assert.Equal((AxisKind.Log10, "Dose", true, (bool?)true), (result.Kind, result.Title, result.IsReversed, result.HasGridLines));
        Assert.Equal(
            Axis.Log10(new Range<int>(1, 1000)).WithTicks([1, 30, 1000], ["low", "middle", "high"]).WithMinorTicks([3, 300])
                .WithTitle("Dose").Reverse().WithGridLines(),
            result);

        // The limits and the ticks reach the page.
        var scale = Figure.Single(updated).Prepare(Token).Panels[0].X;
        Assert.Equal((ExactNumber.FromInteger(1), ExactNumber.FromInteger(1000)), (scale.Domain!.Start, scale.Domain.End));
        Assert.Equal(["low", "middle", "high"], scale.RequestedTicks!.Value.Select(tick => tick.Label));

        // The original is the same object with the same settings.
        Assert.Same(axis, panel.X);
        Assert.Null(axis.HasGridLines);
        Assert.Equal(Figure.Single(Plots.Points(_x, _y).WithX(axis)), figure);

        static Panel AddGridLines(Panel panel) => panel.X is { } axis ? panel.WithX(axis.WithGridLines()) : panel;
    }

    [Fact]
    public void AnInferredAxisStaysNullAfterPreparation()
    {
        // Preparation gives these axes the names of the series, and the first one categories.
        var city = new Series<string>(["Oslo", "Bergen"]).WithName("city").WithCategories(CategorySet.Create(["Oslo", "Bergen"]));
        var panel = Plots.Points(city, new Series<int>([3, 4]).WithName("trips"));
        var figure = Figure.Single(panel);
        var prepared = figure.Prepare(Token).Panels[0];
        Assert.Equal((ScaleKind.Category, "city", "trips"), (prepared.X.Kind, prepared.X.Title, prepared.Y.Title));

        Assert.Null(panel.X);
        Assert.Null(panel.Y);
        Assert.Equal(BarLayout.Overlay, panel.BarLayout);

        // An axis that says nothing but its kind still differs from no axis.
        var linear = Axis.Linear();
        var explicitPanel = panel.WithY(linear);
        Assert.Null(explicitPanel.X);
        Assert.Same(linear, explicitPanel.Y);
        Assert.Null(linear.Title);
    }

    [Fact]
    public void APanelKeepsItsSettingsWhenItsLayersChange()
    {
        var (x, y) = (Axis.Category(), Axis.Linear().WithTitle("Count"));
        var panel = Plots.Bars(["a"], [1]).WithX(x).WithY(y).WithBarLayout(BarLayout.Stacked);
        Panel[] changed =
            [panel, panel.Add(Mark.Bars(["a"], [2])), panel.ReplaceLayer("layer-1", Mark.Bars(["a"], [3])), panel.WithEqualUnits()];

        Assert.All(changed, panel => Assert.Equal((x, y, BarLayout.Stacked), (panel.X, panel.Y, panel.BarLayout)));
    }

    [Fact]
    public void AnAxisGivesItsKind()
    {
        var (limits, start) = (new Range<int>(1, 2), DateTimeOffset.UnixEpoch);
        (AxisKind Kind, Axis Axis)[] axes =
        [
            (AxisKind.Linear, Axis.Linear()), (AxisKind.Linear, Axis.Linear(limits)),
            (AxisKind.Log10, Axis.Log10()), (AxisKind.Log10, Axis.Log10(limits)),
            (AxisKind.SquareRoot, Axis.SquareRoot()), (AxisKind.SquareRoot, Axis.SquareRoot(limits)),
            (AxisKind.Utc, Axis.Utc()), (AxisKind.Utc, Axis.Utc(start, start.AddDays(1))),
            (AxisKind.Category, Axis.Category()),
        ];

        Assert.All(axes, pair => Assert.Equal(pair.Kind, pair.Axis.Kind));
        Assert.Equal(Enum.GetValues<AxisKind>(), axes.Select(pair => pair.Kind).Distinct());
        Assert.All(axes, pair => Assert.Equal(
            (null, false, null, null, null),
            (pair.Axis.Title, pair.Axis.IsReversed, pair.Axis.Margin, pair.Axis.HasGridLines, pair.Axis.HasMinorGridLines)));
    }

    [Fact]
    public void AnAxisTellsAnExplicitDefaultFromNoChoice()
    {
        var axis = Axis.Linear();
        Assert.Null(axis.Margin);
        Assert.Equal(0.05, axis.WithMargin(0.05).Margin);
        Assert.Null(axis.Title);
        Assert.Equal("", axis.WithTitle("").Title);

        // Each pair is the choice for major ticks and the choice for minor ticks.
        Assert.Equal((null, null), Lines(axis));
        Assert.Equal((true, null), Lines(axis.WithGridLines()));
        Assert.Equal((null, true), Lines(axis.WithMinorGridLines()));
        Assert.Equal((false, null), Lines(axis.WithGridLines().WithGridLines(false)));
        Assert.Equal((null, false), Lines(axis.WithMinorGridLines(false)));
        Assert.False(axis.Reverse().Reverse().IsReversed);

        static (bool?, bool?) Lines(Axis axis) => (axis.HasGridLines, axis.HasMinorGridLines);
    }

    [Fact]
    public void AHelperCanKeepGridLinesThatTheCallerHid()
    {
        var (unset, hidden) = (Axis.Linear(), Axis.Linear().WithGridLines(false));
        Assert.True(ShowByDefault(unset).HasGridLines);
        Assert.Same(hidden, ShowByDefault(hidden));

        // The choice counts in equality, and both axes draw the same.
        Axis[] same = [hidden, unset.WithMinorGridLines(false)];
        Assert.All(same, axis =>
        {
            Assert.NotEqual(unset, axis);
            Assert.Equal(Write(unset.WithMinorTicks([20])), Write(axis.WithMinorTicks([20])));
        });

        static Axis ShowByDefault(Axis axis) => axis.HasGridLines is null ? axis.WithGridLines() : axis;
        static string Write(Axis axis) =>
            SvgFile.Write(FixedTextLayout.Create(Figure.Single(Plots.Points(_x, _y).WithX(axis)).Prepare(Token)).Picture);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(double.Epsilon)]
    [InlineData(0.1)]
    [InlineData(1.0 / 3)]
    [InlineData(0.30000000000000004)]
    [InlineData(0.99999999999999989)]
    [InlineData(1)]
    public void AMarginReadsBackAsTheSameNumber(double margin)
    {
        // The axis holds the margin as a decimal fraction.
        Assert.Equal(margin, Axis.Linear().WithMargin(margin).Margin);
    }

    [Fact]
    public void ALayerNamesTheMethodThatMadeIt()
    {
        var unit = new Range<double>(0, 1);
        var fit = LinearRegression.Fit<int, double>([0, 1, 2], [1, 3, 4]);
        (LayerKind Kind, Layer Layer)[] layers =
        [
            (LayerKind.Points, Mark.Points(_x, _y)),
            (LayerKind.Line, Mark.Line(_x, _y)),
            (LayerKind.Step, Mark.Step(_x, _y, StepPosition.End)),
            (LayerKind.Area, Mark.Area(_x, _y, 0)),
            (LayerKind.Band, Mark.Band(_x, _y, _y)),
            (LayerKind.RangeX, Mark.RangeX(_x, _y, _y, caps: false)),
            (LayerKind.RangeY, Mark.RangeY(_x, _y, _y, caps: true)),
            (LayerKind.RuleX, Mark.RuleX(1)),
            (LayerKind.RuleY, Mark.RuleY(1)),
            (LayerKind.Bars, Mark.Bars(_x, _y)),
            (LayerKind.Counts, Mark.Counts(_x)),
            (LayerKind.Histogram, Mark.Histogram(_y, Bins.Edges([0.0, 5]), HistogramScale.Count)),
            (LayerKind.Rectangles, Mark.Rectangles([0], [1], [0], [1])),
            (LayerKind.BoxPlot, Mark.BoxPlot(_y)),
            (LayerKind.Violin, Mark.Violin(_y)),
            (LayerKind.Ecdf, Mark.Ecdf(_y)),
            (LayerKind.QqPlot, Mark.QqPlot(_y, NormalDistribution.Standard)),
            (LayerKind.Residuals, Mark.Residuals([1, 2], [3, 4])),
            (LayerKind.FittedLine, Mark.FittedLine(fit, unit)),
            (LayerKind.Function, Mark.Function(x => x, unit, 2)),
            (LayerKind.Contours, Mark.Contours((x, y) => x + y, unit, unit, 2, 2)),
            (LayerKind.HeatMap, Mark.HeatMap(_x, _x, _y)),
            (LayerKind.Text, Mark.Text(_x, _y, ["a", "b", "c"])),
        ];

        Assert.All(layers, pair => Assert.Equal(pair.Kind, pair.Layer.Kind));

        // A new mark needs a kind of its own, and a new kind needs a case here.
        Assert.Equal(Enum.GetValues<LayerKind>(), layers.Select(pair => pair.Kind));
        var factories = typeof(Mark).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(method => method.ReturnType == typeof(Layer)).Select(method => method.Name);
        Assert.Equal(factories.ToHashSet(), Enum.GetNames<LayerKind>().ToHashSet());

        // A new layer has no choices, even for a setting that its mark cannot use.
        Assert.All(layers, pair => Assert.All(Settings(pair.Layer), setting => Assert.Null(setting.Value)));
    }

    [Fact]
    public void ALayerTellsAnExplicitDefaultFromNoChoice()
    {
        var (boxes, text, cells) = (Mark.BoxPlot(_y), Mark.Text([1], [2], ["a"]), Mark.HeatMap(_x, _x, _y));
        Check(boxes.WithTitle(""), nameof(Layer.Title), "");
        Check(boxes.WithOpacity(1), nameof(Layer.Opacity), 1.0);
        Check(boxes.WithLineWidth(2), nameof(Layer.LineWidth), 2.0);
        Check(boxes.WithDashes(LineDashes.Solid), nameof(Layer.Dashes), LineDashes.Solid);
        Check(boxes.WithMarker(MarkerShape.Disc), nameof(Layer.Marker), MarkerShape.Disc);
        Check(boxes.WithMarkerSize(6), nameof(Layer.MarkerSize), 6.0);
        Check(Mark.Bars(_x, _y).WithFillPattern(FillPattern.Plain), nameof(Layer.FillPattern), FillPattern.Plain);
        Check(boxes.WithColor(Colors.Transparent), nameof(Layer.Color), Colors.Transparent);
        Check(boxes.WithColor(new(1, 2, 3, 4)), nameof(Layer.Color), new Rgba32(1, 2, 3, 4));
        Check(cells.WithCellLabels(), nameof(Layer.CellLabels), TickFormat.Automatic);
        Check(cells.WithCellLabels(TickFormat.Percent(1)), nameof(Layer.CellLabels), TickFormat.Percent(1));

        var placed = text.WithTextPlacement(TextPlacement.Above);
        Assert.Equal((TextPlacement.Above, 6.0), (placed.TextPlacement, placed.TextDistance));
        Assert.Equal((TextPlacement.Left, 0.0), Read(text.WithTextPlacement(TextPlacement.Left, 0)));

        static (TextPlacement?, double?) Read(Layer layer) => (layer.TextPlacement, layer.TextDistance);

        static void Check(Layer layer, string name, object expected)
        {
            var (setting, value) = Assert.Single(Settings(layer), setting => setting.Value is not null);
            Assert.Equal((name, expected), (setting, value));
        }
    }

    [Fact]
    public void AnExplicitDefaultOpacityOrWidthCountsInEqualityAndDrawsTheSame()
    {
        var line = Mark.Line(_x, _y).WithTitle("Fit");
        Assert.NotEqual(line, line.WithOpacity(1));
        Assert.NotEqual(line, line.WithLineWidth(2));

        foreach (var same in new[] { line.WithOpacity(1), line.WithLineWidth(2) })
        {
            Assert.Equal(Write(Figure.Single(Panel.Create(line))), Write(Figure.Single(Panel.Create(same))));

            // The two lines of a panel share a row of its legend, and two panels share a legend.
            Assert.Single(LegendEntry.Group(Figure.Single(Panel.Create(line, same)).Prepare(Token).Panels[0].Layers));
            Assert.True(Figure.Grid(1, 2, Panel.Create(line), Panel.Create(same)).WithSharedLegend().TryPrepare(Token, out _, out _));
        }

        static string Write(Figure figure) => SvgFile.Write(FixedTextLayout.Create(figure.Prepare(Token)).Picture);
    }

    [Fact]
    public void AFigureGivesItsTextThemeAndSharing()
    {
        var panel = Plots.Points(_x, _y);
        var grid = Figure.Grid(1, 2, panel, panel);
        Assert.Equal((null, null, PlotTheme.Light), (grid.Title, grid.Description, grid.Theme));
        Assert.Equal((AxisSharing.Independent, AxisSharing.Independent, false, false), Sharing(grid));

        var changed = grid.WithSharedX(AxisSharing.Column).WithSharedY(AxisSharing.Row).WithSharedLegend().WithSharedColorScale()
            .WithTitle("Trips").WithDescription("Trips by distance").WithTheme(PlotTheme.Dark);
        Assert.Equal(("Trips", "Trips by distance", PlotTheme.Dark), (changed.Title, changed.Description, changed.Theme));
        Assert.Equal((AxisSharing.Column, AxisSharing.Row, true, true), Sharing(changed));
        Assert.Equal((AxisSharing.Independent, AxisSharing.Row, true, false), Sharing(changed.WithSharedX(AxisSharing.Independent).WithSharedColorScale(false)));
        Assert.Equal((AxisSharing.Independent, AxisSharing.Independent, false, false), Sharing(grid));

        // Each panel still gives its own settings, which are not those of the group.
        Assert.All(changed.Panels, panel => Assert.Null(panel.X));
        var hidden = changed.WithLegend(false);
        Assert.True(hidden.HasSharedLegend);

        // One cell has nothing to share.
        Assert.Equal(
            (AxisSharing.Independent, AxisSharing.Independent, false, false),
            Sharing(Figure.Single(panel).WithSharedX().WithSharedY().WithSharedLegend().WithSharedColorScale()));
        var surface = Figure.Single(Plots.Surface((x, y) => x + y, new(0, 1), new(0, 1), 2, 2)).WithSharedX().WithTitle("Sum");
        Assert.Equal((AxisSharing.Independent, AxisSharing.Independent, false, false), Sharing(surface));
        Assert.Equal("Sum", surface.Title);

        static (AxisSharing, AxisSharing, bool, bool) Sharing(Figure figure) =>
            (figure.SharedX, figure.SharedY, figure.HasSharedLegend, figure.HasSharedColorScale);
    }

    [Fact]
    public void SettingsCanBeReadFromAFigureThatCannotBePrepared()
    {
        var layer = Mark.Points([-1], [2]).WithTitle("Loss").WithMarker(MarkerShape.Cross);
        var figure = Figure.Single(Panel.Create(layer).WithX(Axis.Log10().WithMargin(0.5))).WithTitle("Invalid");
        Assert.False(figure.TryPrepare(Token, out _, out _));

        Assert.Equal("Invalid", figure.Title);
        var panel = Assert.Single(figure.Panels);
        Assert.Equal((AxisKind.Log10, 0.5), (panel.X!.Kind, panel.X.Margin));
        Assert.Equal((LayerKind.Points, "Loss", MarkerShape.Cross), (panel.Layers[0].Kind, panel.Layers[0].Title, panel.Layers[0].Marker));
    }

    [Fact]
    public void AColumnGivesItsNameLengthAndMissingRows()
    {
        var named = Column.FromSeries(new Series<int>([10, 40]).WithName("stage"));
        Assert.Equal(("stage", 2), (named.Name, named.Length));
        Check(named, true, true);

        double[] source = [1, double.NaN, 3];
        var copy = Column.Copy(source);
        Assert.Null(copy.Name);
        Check(copy, true, false, true);

        // The copy keeps its own rows.
        source[0] = double.NaN;
        Check(copy, true, false, true);

        Check(Column.Copy([1, 2, 3], [true, false, true]), true, false, true);
        Check(Column.FromNullable<int>([null, 2]), false, true);
        Check(Column.FromNullable<string>(["a", null]), true, false);
        Check(Column.Copy<NaInt<int>>([NaInt<int>.Na, 2]), false, true);
        Check(Column.Share(ImmutableArray.Create(double.PositiveInfinity, double.NaN)), true, false);
        Check(Column.Copy(Array.Empty<int>()));

        static void Check<T>(Column<T> column, params bool[] valid)
            where T : notnull
        {
            Assert.Equal(valid.Length, column.Length);
            Assert.Equal(valid, Enumerable.Range(0, column.Length).Select(column.IsValid));
            Assert.Throws<ArgumentOutOfRangeException>("row", () => column.IsValid(-1));
            Assert.Throws<ArgumentOutOfRangeException>("row", () => column.IsValid(column.Length));
        }
    }

    private static (string Name, object? Value)[] Settings(Layer layer) =>
    [
        (nameof(Layer.Title), layer.Title), (nameof(Layer.Color), layer.Color), (nameof(Layer.Opacity), layer.Opacity),
        (nameof(Layer.LineWidth), layer.LineWidth), (nameof(Layer.Dashes), layer.Dashes), (nameof(Layer.Marker), layer.Marker),
        (nameof(Layer.MarkerSize), layer.MarkerSize), (nameof(Layer.FillPattern), layer.FillPattern),
        (nameof(Layer.TextPlacement), layer.TextPlacement), (nameof(Layer.TextDistance), layer.TextDistance),
        (nameof(Layer.CellLabels), layer.CellLabels),
    ];
}
