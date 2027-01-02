// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Plot.Raster;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;
using Gallery = Axiotypic.Plot.FSharp.Tests.Gallery;

namespace Axiotypic.Plot.Tests;

public class GalleryTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void IndependentPanels()
    {
        var height = Panel.Create(Mark.RangeY([1, 2], [10, 20], [15, 25], caps: false).WithKey("limits"))
            .WithY(Axis.Linear().WithTitle("Height (cm)"));
        var mass = Panel.Create(Mark.RangeY([1, 2], [3, 4], [5, 6], caps: false).WithKey("limits"))
            .WithY(Axis.Linear().WithTitle("Mass (g)"));
        var time = Plots.Line([1, 2], [7, 9]).WithY(Axis.Linear().WithTitle("Time (s)"));
        var figure = Figure.Grid(2, 2, height, mass, null, time).WithTitle("Measurements");

        Compare("grid", figure, Gallery.grid());
    }

    [Fact]
    public void SharedPanels()
    {
        var first = Mark.Line(Column.Copy([0, 2]), Column.Copy([12, 16])).WithKey("sensor").WithTitle("Temperature");
        var second = Mark.Line(Column.Copy([1, 4]), Column.Copy([10, 18])).WithKey("sensor").WithTitle("Temperature");
        var figure = Figure.Grid(1, 2, Panel.Create(first), Panel.Create(second))
            .WithSharedX().WithSharedY(AxisSharing.Row).WithSharedLegend();

        Compare("shared-grid", figure, Gallery.sharedGrid());
    }

    [Fact]
    public void ColoredPoints()
    {
        int[] east = [0, 1, 2, 3, 4, 5];
        int[] north = [2, 4, 1, 3, 5, 2];
        int?[] moisture = [12, 18, 25, null, 31, 44];
        var points = Mark.Points(Column.Copy(east), Column.Copy(north))
            .WithColorValues(Column.FromNullable(moisture)).WithMarkerSize(12).WithKey("samples");
        var panel = Panel.Create(points)
            .WithX(Axis.Linear().WithTitle("East (m)")).WithY(Axis.Linear().WithTitle("North (m)"))
            .WithColorScale(ColorScale.LowToHigh(new Range<int>(10, 40)).WithTitle("Moisture (%)").WithMissingLabel("Not measured"));
        var figure = Figure.Single(panel).WithTitle("Soil moisture by position");

        Compare("colored-points", figure, Gallery.coloredPoints());
    }

    [Fact]
    public void SharedColors()
    {
        static Panel Residuals(int[] x, int[] y, int[] errors) =>
            Panel.Create(Mark.Points(x, y).WithColorValues(errors).WithMarkerSize(12).WithKey("residuals"));
        var first = Residuals([1, 2, 3], [1, 3, 2], [-10, 0, 10])
            .WithColorScale(ColorScale.Around(0).WithTitle("Residual (mm)"));
        var second = Residuals([1, 3], [2, 1], [0, 10]);
        var figure = Figure.Grid(1, 2, first, second).WithSharedColorScale();

        Compare("shared-colors", figure, Gallery.sharedColors());
    }

    [Fact]
    public void HeatMap()
    {
        // A row for each school and a column for each term. NaN marks a term without a test.
        double[] change = [-1, -0.25, 0.5, 0, double.NaN, 0.75, 0.25, 0.5, 1];
        var heatMap = Mark.HeatMap(["Autumn", "Spring", "Summer"], ["Ash Road", "Bridge", "Castle"], new ReadOnlyTensorSpan<double>(change, [3, 3]))
            .WithCellLabels().WithKey("change");
        var panel = Panel.Create(heatMap)
            .WithX(Axis.Category().WithTitle("Term")).WithY(Axis.Category().WithTitle("School"))
            .WithColorScale(ColorScale.Around(0.0).WithTitle("Change in score").WithMissingLabel("No test"));
        var figure = Figure.Single(panel).WithTitle("Change in reading score by school and term");

        Compare("heat-map", figure, Gallery.heatMap());
    }

    [Fact]
    public void Violins()
    {
        int[] north = [2, 3, 3, 4, 4, 4, 5, 5, 6, 7, 8, 14];
        int[] south = [3, 4, 6, 7, 8, 9, 9, 10, 10, 11, 12, 13];
        int[] west = [5, 6, 6];
        string[] routes = [.. north.Select(_ => "North"), .. south.Select(_ => "South"), .. west.Select(_ => "West")];

        // A wait cannot be negative.
        var options = new ViolinOptions { Density = new() { Lower = 0 } };
        var panel = Panel.Create(Mark.Violin(routes, [.. north, .. south, .. west], options).WithKey("waits"))
            .WithY(Axis.Linear(new Range<int>(0, 20)).WithTitle("Wait (min)"));
        var figure = Figure.Single(panel).WithTitle("Distribution of waiting times by route");

        Compare("violins", figure, Gallery.violins());
    }

    [Fact]
    public void EqualUnits()
    {
        double[] east = [0, 3, 11];
        double[] north = [0, 4, -2];
        var panel = Plots.Line(east, north).Add(Mark.Points(Column.Copy(east), Column.Copy(north)))
            .WithX(Axis.Linear().WithTitle("East (km)")).WithY(Axis.Linear().WithTitle("North (km)")).WithEqualUnits();
        var figure = Figure.Single(panel).WithTitle("Two legs of a route");

        Compare("equal-units", figure, Gallery.equalUnits());

        // The legs are 5 and 10 kilometers long.
        var place = Assert.Single(figure.Layout(TestContext.Current.CancellationToken).Panels);
        var lengths = Enumerable.Range(0, 2).Select(i => Math.Sqrt(
            Math.Pow(place.X!.ToPosition(east[i + 1]) - place.X.ToPosition(east[i]), 2)
            + Math.Pow(place.Y!.ToPosition(north[i + 1]) - place.Y.ToPosition(north[i]), 2))).ToArray();
        Assert.Equal(2, lengths[1] / lengths[0], 1e-12);
    }

    [Fact]
    public void BoxPlots()
    {
        string[] routes = ["North", "South", "North", "South", "North", "South", "North", "South", "North"];
        int[] minutes = [2, 3, 3, 5, 4, 7, 5, 9, 14];
        var panel = Plots.BoxPlot(routes, minutes).WithY(Axis.Linear().WithTitle("Wait (min)"));
        var figure = Figure.Single(panel).WithTitle("Waiting times by route");

        Compare("boxes", figure, Gallery.boxes());
    }

    [Fact]
    public void UtcAxis()
    {
        var dates = new[]
        {
            new DateTimeOffset(2024, 2, 1, 2, 0, 0, TimeSpan.FromHours(2)),
            new DateTimeOffset(2024, 3, 1, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2024, 3, 31, 20, 0, 0, TimeSpan.FromHours(-4)),
        };
        var layer = Mark.RangeY(dates, [1, 2, 3], [3, 4, 5], caps: false).WithKey("forecast");
        var x = Axis.Utc().WithTitle("Date").WithUtcTicks(dates).WithTickFormat(TickFormat.Date);
        var panel = Panel.Create(layer).WithX(x);
        var figure = Figure.Single(panel);

        var (layout, _) = Compare("utc", figure, Gallery.utc());
        Assert.Equal(["1 Feb 2024", "1 Mar 2024", "1 Apr 2024"],
            layout.Labels.Where(label => label.Role == LabelRole.XTick).Select(label => label.Text));
        Assert.Contains("Date (UTC) from 2024-01-29T00:00:00.0000000Z to 2024-04-04T00:00:00.0000000Z.", figure.Prepare(Token).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void GroupedBars()
    {
        string[] days = ["Mon", "Tue", "Wed"];
        var morning = Mark.Bars(days, [4, 2, 6]).WithTitle("Morning");
        var evening = Mark.Bars(days, [3, 5, 2]).WithTitle("Evening");
        var panel = Panel.Create(morning, evening).WithBarLayout(BarLayout.Grouped);
        var figure = Figure.Single(panel).WithTitle("Orders by shift");

        Compare("groupedBars", figure, Gallery.groupedBars());
        Assert.Contains("Morning (grouped bars, series 1 of 2), 3 bars, 0 omitted.", figure.Prepare(Token).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void StackedBars()
    {
        string[] days = ["Mon", "Tue", "Wed"];
        var north = Mark.Bars(days, [3, -2, 4]).WithTitle("North");
        var south = Mark.Bars(days, [2, -4, -1]).WithTitle("South");
        var panel = Panel.Create(north, south).WithBarLayout(BarLayout.Stacked);
        var figure = Figure.Single(panel).WithTitle("Change in stock");

        Compare("stackedBars", figure, Gallery.stackedBars());
        Assert.Contains("North (stacked bars), 3 segments, 0 omitted.", figure.Prepare(Token).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void StepLine()
    {
        var panel = Plots.Step([0, 2, 5, 6], [8, 3, 12, 7], StepPosition.End);
        var figure = Figure.Single(panel).WithTitle("Units in stock");

        Compare("step", figure, Gallery.step());
        Assert.Contains("layer-1 (step line, changes at interval end), 4 observations, 0 omitted.", figure.Prepare(Token).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void Residuals()
    {
        var y = Axis.Linear(new Range<int>(-12, 12)).WithTitle("Residual").WithTicks([-10, 0, 10], ["−10", "0", "10"]).WithGridLines();
        var panel = Plots.Residuals([1, 3, 21], [9, -10, 1]).WithY(y);
        var figure = Figure.Single(panel).WithTitle("Residuals against fitted values");

        Compare("residuals", figure, Gallery.residuals());
        Assert.Contains("residuals (observed minus fitted), 3 observations, 0 omitted.", figure.Prepare(Token).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void QqPlot()
    {
        var scores = Mark.QqPlot([1, 0, -1, 0], NormalDistribution.Standard).WithKey("scores");
        var panel = Panel.Create(scores)
            .WithX(Axis.Linear(new Range<int>(-2, 2)).WithTitle("Standard normal quantile"))
            .WithY(Axis.Linear(new Range<int>(-2, 2)).WithTitle("Observed score"));
        var figure = Figure.Single(panel).WithTitle("Normal quantile comparison");

        Compare("quantiles", figure, Gallery.quantiles());
        Assert.Contains("(Q–Q plot, midpoint probabilities), 4 observations, 0 omitted.", figure.Prepare(Token).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void Ecdf()
    {
        var layer = Mark.Ecdf([4, 1, 2, 2, 4, 4]).WithKey("readings").WithTitle("Readings");
        var panel = Panel.Create(layer)
            .WithX(Axis.Linear(new Range<int>(0, 5)).WithTitle("Value"))
            .WithY(Axis.Linear().WithTitle("Cumulative probability").WithTickFormat(TickFormat.Percent(0)));
        var figure = Figure.Single(panel).WithTitle("Observed values");

        Compare("ecdf", figure, Gallery.ecdf());
        Assert.Contains("Readings (empirical cumulative distribution), 6 observations, 3 jumps.",
            figure.Prepare(Token).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void NonlinearAxes()
    {
        var limits = Mark.RangeY([1, 10, 100], [0, 1, 4], [1, 4, 9], caps: false).WithKey("limits");
        var panel = Panel.Create(limits)
            .WithX(Axis.Log10().WithTitle("Dose (mg)").WithGridLines())
            .WithY(Axis.SquareRoot(new Range<int>(0, 9)).WithTitle("Count").WithGridLines());
        var figure = Figure.Single(panel);

        Compare("nonlinear", figure, Gallery.nonlinear());
        Assert.Contains("Dose (mg) (log10) from 0.794328 to 125.8925. Count (square root) from 0 to 9.", figure.Prepare(Token).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void MinorTicks()
    {
        var dose = Axis.Log10(new Range<int>(1, 100)).WithTitle("Dose (mg)")
            .WithMinorTicks([2, 5, 20, 50]).WithGridLines().WithMinorGridLines();
        var response = Axis.Linear(new Range<int>(0, 50)).WithTitle("Response (%)")
            .WithMinorTicks([5, 15, 25, 35, 45]).WithGridLines();
        var panel = Plots.Points([2, 20, 50], [12, 31, 46]).WithX(dose).WithY(response);

        Compare("minor-ticks", Figure.Single(panel).WithTitle("Response by dose"), Gallery.minorTicks());
    }

    [Fact]
    public void FittedLine()
    {
        int[] x = [0, 1, 10];
        double[] y = [10, -7, 22];
        var domain = new Range<int>(0, 10);
        var panel = Plots.Points(x, y)
            .Add(Mark.FittedLine(LinearRegression.Fit(x, y), domain).WithTitle("Least squares"))
            .WithX(Axis.Linear(domain).WithTitle("Dose"))
            .WithY(Axis.Linear().WithTitle("Response"));
        var figure = Figure.Single(panel).WithTitle("Response by dose");
        var before = Gallery.write(figure);
        Array.Clear(x);
        Array.Clear(y);

        Assert.Equal(before, Gallery.write(figure));
        Compare("fitted-line", figure, Gallery.fit());
    }

    [Fact]
    public void OrderedCounts()
    {
        var stages = CategorySet.CreateOrdered(40, 10, 70);
        var answers = Series.Create([70, 40, 70], "stage", stages);
        var figure = Figure.Single(Plots.Counts(answers)).WithTitle("Responses by stage");

        Compare("stages", figure, Gallery.stages());
    }

    [Fact]
    public void FunctionCurve()
    {
        double[] values = [0.5, 1, 1.5, 1.75, 2, 2.5, 2.75, 3.5];
        var bins = Bins.Edges<int>([0, 1, 2, 3, 4]);
        var bars = Mark.Histogram(values, bins, HistogramScale.Density).WithTitle("Sample").WithOpacity(0.5);
        var model = new TriangularDistribution(0, 2, 4);
        var curve = Mark.Function(model.Density, new Range<double>(0, 4), 9).WithKey("model").WithTitle("Model");
        var panel = Panel.Create(bars, curve).WithY(Axis.Linear().WithTitle("Density"));
        var figure = Figure.Single(panel).WithTitle("Observed and model densities");

        Compare("density", figure, Gallery.density());
        Assert.Contains("Model (sampled function), 9 samples, 0 nonfinite.", figure.Prepare(Token).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void Contours()
    {
        (double X, double Y)[] observations = [(-1, -1), (0, 1), (1, 0)];
        // The root mean squared error of a line.
        double Error(double slope, double intercept) =>
            Math.Sqrt(observations.Average(point => Square(point.Y - intercept - (slope * point.X))));
        static double Square(double value) => value * value;

        var errors = Mark.Contours(Error, new(-2, 3), new(-2, 2), 41, 33, [1, 1.5, 2, 2.5]).WithKey("error").WithTitle("Error");
        var panel = Panel.Create(errors)
            .WithX(Axis.Linear().WithTitle("Slope")).WithY(Axis.Linear().WithTitle("Intercept"));
        var figure = Figure.Single(panel).WithTitle("Error of a line by slope and intercept");

        var (layout, _) = Compare("contours", figure, Gallery.contours());
        Assert.Empty(layout.Diagnostics);
        Assert.Contains(
            "Error (lines of equal value), levels 1, 1.5, 2, 2.5, 1353 grid positions, 0 missing. "
                + "Lowest value 0.7071 at Slope 0.5 and Intercept 0.",
            figure.Prepare(Token).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void Surface()
    {
        static double Error(double slope, double intercept) =>
            Math.Sqrt(0.5 + (2 * Math.Pow(slope - 0.5, 2) / 3) + (intercept * intercept));

        var surface = Plots.Surface(Error, new(-2, 3), new(-1.5, 1.5), 51, 31)
            .WithX(Axis.Linear().WithTitle("Slope"))
            .WithY(Axis.Linear().WithTitle("Intercept"))
            .WithZ(Axis.Linear(new Range<double>(0, 3)).WithTitle("Error"))
            .WithView(turn: 30, elevation: 30);
        var figure = Figure.Single(surface).WithTitle("Error by slope and intercept");

        var (layout, _) = Compare("surface", figure, Gallery.surface());
        Assert.Empty(layout.Diagnostics);
        Assert.Contains(
            "Lowest value 0.7071 at Slope 0.5 and Intercept 0. Highest value 2.630 at Slope -2 and Intercept -1.5; ",
            figure.Prepare(Token).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void Histogram()
    {
        double[] values = [0, 1, 1, 2, 4];
        double[] edges = [0, 1, 4];
        var layer = Mark.Histogram(values, Bins.Edges(edges), HistogramScale.Density);

        Compare("histogram", Figure.Single(Panel.Create(layer)), Gallery.histogram());
    }

    [Fact]
    public void CountHistogram()
    {
        var layer = Mark.Histogram([0.5, 1.25, 1.5, 2], Bins.Edges([0, 1, 2, 3]), HistogramScale.Count);

        var (layout, _) = Compare("count-histogram", Figure.Single(Panel.Create(layer)), Gallery.countHistogram());
        Assert.Equal(["0", "1", "2"], layout.Labels.Where(label => label.Role == LabelRole.YTick).Select(label => label.Text));
    }

    [Fact]
    public void RulesAndRectangles()
    {
        var boxes = Mark.Rectangles([0, 1], [1, 3], [-1, 0], [2, 1]);
        var panel = Panel.Create(boxes, Mark.RuleX(2), Mark.RuleY(0));

        Compare("intervals", Figure.Single(panel), Gallery.intervals());
    }

    [Fact]
    public void EstimatesAndRanges()
    {
        var levels = CategorySet.CreateOrdered(40, 10, 70);
        var stage = Column.FromSeries(Series.Create([10, 70, 40], "stage", levels));
        var ranges = Mark.RangeX(stage, Column.Copy<int>([1, 2, 4]), Column.Copy<int>([3, 2, 7]), caps: true);
        var estimates = Mark.Points(Column.Copy<int>([2, 2, 5]), stage);
        var figure = Figure.Single(Panel.Create(ranges.WithKey("limits"), estimates)).WithTitle("Estimates by stage");

        Compare("ranges", figure, Gallery.ranges());
    }

    [Fact]
    public void FilledArea()
    {
        var panel = Plots.Area([0, 1, 2, 3], [8, 12, 13, 9], 10);
        var figure = Figure.Single(panel).WithTitle("Values around the target");

        Compare("area", figure, Gallery.area());
        Assert.Contains("layer-1 (area to baseline 10), 4 observations, 0 omitted.", figure.Prepare(Token).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void UncertaintyBand()
    {
        int[] x = [0, 1, 2, 3];
        var interval = new BandInterval(IntervalKind.MeanConfidence, 0.95, IntervalCoverage.Pointwise);
        var band = Mark.Band(x, [0, 3, 4, 5], [4, 5, 6, 9], interval).WithKey("limits").WithOpacity(0.3);
        var line = Mark.Line(Column.Copy(x), Column.Copy<int>([2, 4, 5, 7]));
        var figure = Figure.Single(Panel.Create(band, line)).WithTitle("Mean response with pointwise confidence limits");

        Compare("uncertainty", figure, Gallery.uncertainty());
        Assert.Contains("limits (pointwise confidence band for the mean, level 0.95), 4 intervals, 0 omitted.", figure.Prepare(Token).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void BandWithAMissingBound()
    {
        var x = Column.Copy<int>([0, 1, 2, 3, 4]);
        var lower = Column.FromNullable<int>([1, 2, null, 2, 1]);
        var upper = Column.Copy<int>([5, 6, 99, 6, 5]);
        var band = Mark.Band(x, lower, upper).WithKey("limits").WithOpacity(0.5);
        var line = Mark.Line(x, Column.Copy<int>([3, 4, 5, 4, 3]));
        var figure = Figure.Single(Panel.Create(band, line)).WithTitle("Range over time");

        Compare("band", figure, Gallery.band());
    }

    [Fact]
    public void DecimalSecondsAndLargeIntegers()
    {
        const long first = 1L << 53;
        var panel = Plots.Line([first, first + 1], [1m, 1.0000000000000001m]).WithX(Axis.Linear().Reverse());
        var (csharp, fsharp) = Compare("precise", Figure.Single(panel), Gallery.precise());

        // Read from the page edges and midpoint so the check is independent of ToPosition.
        var placed = Assert.Single(csharp.Panels);
        var area = placed.PlotArea;
        var left = placed.X!.FromPosition<long>(area.X);
        var right = placed.X.FromPosition<long>(area.Right);
        var middle = placed.Y!.FromPosition<decimal>((area.Y + area.Bottom) / 2);
        Assert.Equal((first + 1, first, 1.00000000000000005m), (left, right, middle));
        Assert.Equal((left, right, middle), Gallery.readPositions(fsharp));
    }

    [Fact]
    public void MaskAndOption()
    {
        ReadOnlySpan<int> x = [1, 2, 3];
        var panel = Plots.Line(Column.Copy(x), Column.Copy([3.0, 0, 5], [true, false, true]));

        Compare("gap", Figure.Single(panel), Gallery.gap());
    }

    [Fact]
    public void RecordSelectorsKeepOnlyCompletePairs()
    {
        (double X, double Y)[] rows = [(1, 3), (double.NaN, 40), (50, double.NaN), (4, 6)];
        var panel = Plots.Points(rows, row => row.X, row => row.Y);

        Compare("records", Figure.Single(panel), Gallery.records());
    }

    [Fact]
    public void BothLanguagesRejectUnequalLengthsAtConstruction()
    {
        Assert.Throws<ArgumentException>("y", () => Plots.Points([1, 2], [3]));
        Assert.Throws<ArgumentException>("y", () => Gallery.unequal());
    }

    [Fact]
    public void NoCompleteRows()
    {
        var panel = Plots.Points(Column.Copy([1]), Column.FromNullable<double>([null]));

        Compare("empty", Figure.Single(panel), Gallery.empty());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MeasuredLimits(bool limitsFirst)
    {
        var panel = Plots.Line([0.0, 1], [1.0, 3])
            .WithX(Axis.Linear().WithTitle("Time (s)"))
            .WithY(Axis.Linear(new Range<double>(0, 4)).WithTitle("Distance (m)"));

        Compare("measured", Figure.Single(panel), Gallery.measured(limitsFirst));
    }

    [Fact]
    public void FrameAndTensor()
    {
        var source = Source.FromFrame(new DataFrame([new Series<double>([2, 4]).WithName("dose")]));
        var values = new ReadOnlyTensorSpan<double>([3, 7, 5, 9], [2], [2]);
        var panel = Plots.Points(source.Column<double>("dose"), Column.FromTensor(values));

        Compare("frame", Figure.Single(panel), Gallery.frame());
    }

    [Fact]
    public void StyledLines()
    {
        var day = Column.Copy([1, 2, 3]);
        var simulated = Mark.Line(day, Column.Copy([2, 4, 3])).WithTitle("Simulated")
            .WithColor(new(0, 114, 178, 255)).WithOpacity(0.5).WithLineWidth(1);
        var observed = Mark.Line(day, Column.Copy([1, 3, 5])).WithTitle("Observed")
            .WithColor(new(180, 60, 0, 255)).WithLineWidth(3);

        Compare("styled", Figure.Single(Panel.Create(simulated, observed)), Gallery.styled());
    }

    [Fact]
    public void MarkersAndDashes()
    {
        var day = Column.Copy([1, 2, 3]);
        var output = Column.Copy([11, 15, 14]);
        var tolerance = Mark.Rectangles([1], [3], [10], [14]).WithTitle("Tolerance")
            .WithOpacity(0.3).WithFillPattern(FillPattern.HorizontalLines);
        var planned = Mark.Line(day, Column.Copy([10, 12, 14])).WithTitle("Planned").WithDashes(LineDashes.LongDashed);
        var measured = Mark.Line(day, output).WithTitle("Measured").WithDashes(LineDashes.Solid);
        var readings = Mark.Points(day, output).WithTitle("Measured").WithMarker(MarkerShape.Diamond).WithMarkerSize(10);

        var (layout, _) = Compare("marked", Figure.Single(Panel.Create(tolerance, planned, measured, readings)), Gallery.marked());
        Assert.Empty(layout.Diagnostics);
        Assert.Equal(3, layout.Labels.Count(label => label.Role == LabelRole.Legend));
    }

    [Fact]
    public void LabeledPoints()
    {
        int[] number = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
        decimal[] energy = [13.60m, 24.59m, 5.39m, 9.32m, 8.30m, 11.26m, 14.53m, 13.62m, 17.42m, 21.56m, 5.14m, 7.65m];
        string[] symbols = ["H", "He", "Li", "Be", "B", "C", "N", "O", "F", "Ne", "Na", "Mg"];
        var panel = Plots.Points(number, energy)
            .Add(Mark.Text(number, energy, symbols).WithTextPlacement(TextPlacement.Above, 12)
                .WithTextConnector(TextConnector.Arrow).WithKey("symbols"))
            .WithX(Axis.Linear().WithTitle("Atomic number"))
            .WithY(Axis.Linear().WithTitle("First ionization energy (eV)"));
        var figure = Figure.Single(panel).WithTitle("Energy to remove an electron");

        var (layout, fsharpLayout) = Compare("labeled-points", figure, Gallery.labeledPoints());
        Assert.Equal(symbols, layout.Labels.Where(label => label.Role == LabelRole.Text).Select(label => label.Text));
        Assert.Empty(layout.Diagnostics);
        Assert.Empty(figure.Layout(TestContext.Current.CancellationToken).Diagnostics);
        using var csharp = new MemoryStream();
        using var fsharp = new MemoryStream();
        layout.WritePng(csharp, 0.5, cancellationToken: TestContext.Current.CancellationToken);
        fsharpLayout.WritePng(fsharp, 0.5, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(csharp.ToArray(), fsharp.ToArray());
    }

    [Fact]
    public void SharedLegend()
    {
        string[] regions = ["West", "East"];
        var bars = Panel.Create(Mark.Bars(regions, [2, 3]).WithTitle("Sales")).WithX(Axis.Category());
        var original = Figure.Single(bars);
        var before = Gallery.write(original);
        var points = Mark.Points(Column.Copy(regions), Column.Copy([1, 2])).WithTitle("Sales");
        var light = Figure.Single(bars.Add(points)).WithDescription("Sales by region");
        var figure = light.WithTheme(PlotTheme.Dark);

        Compare("shared", figure, Gallery.shared());
        Assert.Equal(before, Gallery.write(original));
        Assert.NotEqual(Gallery.write(light), Gallery.write(figure));
    }

    [Fact]
    public void BothLanguagesReportTheSameDataErrors()
    {
        var panel = Plots.Points(["low", "high"], [1.0, double.PositiveInfinity]).WithX(Axis.Linear());
        Assert.False(Figure.Single(panel).TryPrepare(out var prepared, out var diagnostics));
        Assert.Null(prepared);
        var result = Gallery.invalidData();
        Assert.True(result.IsError);

        Assert.Equal(
            [
                (PlotDiagnosticCode.AxisTypeMismatch, "panel-1", "layer-1", "x", null),
                (PlotDiagnosticCode.InvalidData, "panel-1", "layer-1", "y", 1),
            ],
            diagnostics.Select(Location));
        Assert.Equal(diagnostics.Select(Location), result.ErrorValue.Select(Location));
    }

    [Fact]
    public void BothLanguagesReportTheSameLayoutErrors()
    {
        var figure = Figure.Single(Plots.Line([1, 2, 3], [3.0, double.NaN, 5]));
        var size = new SizeD(20, 20);
        var style = new TextStyle(DejaVuSans.Regular, 12);
        Assert.False(figure.Prepare(Token).TryLayout(size, style, out var layout, out var diagnostics));
        Assert.Null(layout);
        var result = Gallery.smallPage(size, style);
        Assert.True(result.IsError);

        Assert.Equal(
            [
                (PlotDiagnosticCode.NotEnoughSpace, "panel-1", null, "x", null),
                (PlotDiagnosticCode.NotEnoughSpace, "panel-1", null, "y", null),
            ],
            diagnostics.Select(Location));
        Assert.Equal(diagnostics.Select(Location), result.ErrorValue.Select(Location));
    }

    [Fact]
    public void BothLanguagesReportTheSameDeclinedAndReplacedLabel()
    {
        var first = Figure.Single(Plots.Line(Column.Copy([1, 2, 3]), Column.FromNullable<double>([3, null, 5]))).WithTitle("a漢");
        var second = FSharp.Figure.withTitle("a漢", Gallery.gap());
        using var output = new MemoryStream();
        var left = Assert.Throws<PlotException>(() => first.WriteSvg(output));
        var right = Assert.Throws<PlotException>(() => Gallery.write(second));
        Assert.Equal(0, output.Length);
        Assert.Equal(left.Diagnostics.Select(Describe), right.Diagnostics.Select(Describe));

        var style = new TextStyle(DejaVuSans.Regular, 12) { UnsupportedText = UnsupportedText.Replace };
        var a = first.Prepare(Token).Layout(new(640, 480), style, CultureInfo.InvariantCulture, TestContext.Current.CancellationToken);
        var b = second.Prepare(Token).Layout(new(640, 480), style, CultureInfo.InvariantCulture, TestContext.Current.CancellationToken);
        Assert.Equal(a.Diagnostics.Select(Describe), b.Diagnostics.Select(Describe));
        Assert.Equal(SvgFile.Write(a.Picture), SvgFile.Write(b.Picture));

        static (PlotDiagnosticCode, string?, int?, int?) Describe(PlotDiagnostic diagnostic)
        {
            return (diagnostic.Code, diagnostic.Label, diagnostic.Text?.Start, diagnostic.Text?.Length);
        }
    }

    private static (PlotDiagnosticCode, string?, string?, string?, int?) Location(PlotDiagnostic diagnostic)
    {
        return (diagnostic.Code, diagnostic.Panel, diagnostic.Layer, diagnostic.Channel, diagnostic.Row);
    }

    private static (PlotLayout CSharp, PlotLayout FSharp) Compare(string name, Figure csharp, Figure fsharp)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "ExpectedText", $"{name}.txt");
        var expected = File.ReadAllText(path).ReplaceLineEndings("\n");
        var first = csharp.Prepare();
        var second = fsharp.Prepare();
        Assert.Equal(expected, TableEmitter.Write(first));
        Assert.Equal(expected, TableEmitter.Write(second));
        Assert.Equal(first.Summary, second.Summary);

        var size = new SizeD(1200, 800);
        var style = new TextStyle(DejaVuSans.Regular, 12);
        var left = first.Layout(size, style, CultureInfo.InvariantCulture);
        var right = second.Layout(size, style, CultureInfo.InvariantCulture);
        Assert.Equal<PlacedLabel>(left.Labels, right.Labels);
        Assert.Equal(left.Diagnostics.Select(Location), right.Diagnostics.Select(Location));
        Assert.Equal(SvgFile.Write(left.Picture), SvgFile.Write(right.Picture));

        // Exchange figures across the language boundary and use the style-free writer in both directions.
        using var output = new MemoryStream();
        fsharp.WriteSvg(output);
        Assert.Equal(Gallery.write(csharp), output.ToArray());
        return (left, right);
    }
}
