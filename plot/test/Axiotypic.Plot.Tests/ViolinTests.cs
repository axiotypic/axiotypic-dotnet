// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Xml.Linq;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;
using Axiotypic.Statistics;

namespace Axiotypic.Plot.Tests;

/// <summary>Checks the shapes on the page against values from outside this library.</summary>
/// <remarks>
/// The bandwidths, peaks and heights come from NumPy 2.6.0 and SciPy 1.18.1: Silverman's rule with linear quartiles, and the mean
/// of <c>scipy.stats.norm.pdf</c>, with reflections at the limits.
/// </remarks>
public class ViolinTests
{
    // One to ten. The other sample doubles each value, so its bandwidth doubles and its density halves.
    private const double Bandwidth = 1.719286404692283;
    private const double Peak = 0.0996813060031899;

    private const double ShareBandwidth = 0.16421371185631892;
    private const double ShareHeightAtZero = 2.570663806127943;
    private const double ShareHeightAtOne = 0.8943043667875245;

    // The area under straight lines between the points of a curve is 1 to within 0.0001. The rest allows for three decimals in SVG.
    private const double AreaTolerance = 0.001;
    private const double WidthTolerance = 0.01;

    private static readonly double[] _values = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];
    private static readonly double[] _shares = [0, 0, 0.05, 0.1, 0.1, 0.2, 0.3, 0.5, 0.9, 1];
    private static readonly ViolinOptions _unitInterval = new() { Density = new() { Lower = 0, Upper = 1 } };

    [Theory]
    [InlineData(ViolinScale.EqualArea, 0.8, 0.4, 1)]
    [InlineData(ViolinScale.EqualWidth, 0.8, 0.8, 2)]
    public void TheScaleSetsTheAreaAndTheWidthOfEachShape(ViolinScale scale, double first, double second, double areaRatio)
    {
        var prepared = Prepare(TwoSamples(new() { Scale = scale }));
        var table = prepared.GetTable("layer-1");
        Assert.Equal([Bandwidth, 2 * Bandwidth], table.Values<double>("bandwidth"), (a, b) => Math.Abs(a - b) < 1e-12);
        Assert.Equal([first, second], table.Values<double>("width"), (a, b) => Math.Abs(a - b) < 1e-12);
        Assert.Equal([scale, scale], table.Values<ViolinScale>("scale"));
        Assert.Equal(["density", "density"], table.Values<string>("shape"));
        Assert.Contains(
            scale == ViolinScale.EqualArea
                ? "(violin plot, equal areas, Silverman bandwidth 1.719 to 3.439, linear quartiles), 2 shapes, 0 categories as points, 20 observations, 0 omitted."
                : "(violin plot, equal widths,",
            prepared.Summary, StringComparison.Ordinal);

        var page = new Page(prepared);
        var (a, b) = (page.Shapes[0], page.Shapes[1]);
        Assert.Equal(first * page.Category, Width(a), WidthTolerance);
        Assert.Equal(second * page.Category, Width(b), WidthTolerance);

        // Without scaling, the area is 1. The greatest width stands for the peak.
        var expected = 0.8 / Peak * page.Category * page.Unit;
        Assert.InRange(Area(a) / expected, 1 - AreaTolerance, 1 + AreaTolerance);
        Assert.InRange(Area(b) / (areaRatio * expected), 1 - AreaTolerance, 1 + AreaTolerance);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheOutlineFollowsTheNormalCurvesAroundTheValues(bool reversed)
    {
        var axis = reversed ? Axis.Linear().Reverse() : Axis.Linear();
        var page = new Page(Prepare(TwoSamples(null).WithY(axis)));
        foreach (var (shape, category) in page.Shapes.Select((shape, i) => (shape, i)))
        {
            var bandwidth = Bandwidth * (category + 1);
            var center = page.Area.X + (page.Category * (category + 0.5));
            var curve = Prepare(TwoSamples(null)).GetTable("layer-1").Values<DensityCurve>("density")[category];
            Assert.Equal(2 * curve.Points.Length, shape.Length);
            for (var i = 0; i < curve.Points.Length; i++)
            {
                var value = curve.Points.Span[i];
                var height = _values.Average(x => Normal(value, x * (category + 1), bandwidth));
                var half = 0.4 * page.Category * height / Peak;
                Assert.Equal(center + half, shape[i].X, 0.002);
                Assert.Equal(center - half, shape[^(i + 1)].X, 0.002);
                Assert.Equal(page.Y.ToPosition(value), shape[i].Y, 0.002);
                Assert.Equal(shape[i].Y, shape[^(i + 1)].Y);
            }
        }
    }

    [Fact]
    public void AShapeStopsAtTheLimitsAndKeepsAllItsArea()
    {
        var prepared = Prepare(Plots.Violin(_shares, _unitInterval));
        Assert.Contains("bandwidth 0.1642, limits 0 to 1, linear quartiles", prepared.Summary, StringComparison.Ordinal);
        Assert.Contains("Y from -0.05 to 1.05.", prepared.Summary, StringComparison.Ordinal);
        Assert.Equal(ShareBandwidth, Assert.Single(prepared.GetTable("layer-1").Values<double>("bandwidth")), 1e-12);

        var page = new Page(prepared);
        var shape = Assert.Single(page.Shapes);
        Assert.Equal(page.Y.ToPosition(0), shape.Max(point => point.Y), 0.001);
        Assert.Equal(page.Y.ToPosition(1), shape.Min(point => point.Y), 0.001);

        // The peak is at zero. A curve cut there without reflecting would have half the height and lose 28% of its area.
        var bottom = shape.Where(point => Math.Abs(point.Y - page.Y.ToPosition(0)) < 0.001).ToArray();
        var top = shape.Where(point => Math.Abs(point.Y - page.Y.ToPosition(1)) < 0.001).ToArray();
        Assert.Equal(0.8 * page.Category, Width(bottom), WidthTolerance);
        Assert.Equal(0.8 * page.Category * ShareHeightAtOne / ShareHeightAtZero, Width(top), WidthTolerance);
        Assert.InRange(Area(shape) / (0.8 / ShareHeightAtZero * page.Category * page.Unit), 1 - AreaTolerance, 1 + AreaTolerance);

        var free = new Page(Prepare(Plots.Violin(_shares)));
        Assert.True(free.Shapes[0].Max(point => point.Y) > free.Y.ToPosition(0) + 1);
    }

    [Fact]
    public void OneLimitLeavesTheOtherEndFree()
    {
        var summary = Prepare(Plots.Violin(_values, new() { Density = new() { Lower = 0 } })).Summary;
        Assert.Contains("lower limit 0,", summary, StringComparison.Ordinal);
        summary = Prepare(Plots.Violin(_values, new() { Density = new() { Upper = 10.5 } })).Summary;
        Assert.Contains("upper limit 10.5,", summary, StringComparison.Ordinal);
    }

    [Fact]
    public void AValueOutsideTheLimitsIsReportedWithItsRow()
    {
        var problem = Assert.Single(Problems(Plots.Violin([.. _shares, 1.0000000000000002], _unitInterval)));
        Assert.Equal((PlotDiagnosticCode.InvalidData, "y", 10), (problem.Code, problem.Channel, problem.Row));

        // This decimal is 1 as a double. A category with few values has the same limits as the others.
        Assert.Equal(1, Assert.Single(Problems(Plots.Violin([0.5m, 1.0000000000000000000000000001m], _unitInterval))).Row);
        Assert.Equal(0, Assert.Single(Problems(Plots.Violin([-1e-300, 0.5], _unitInterval))).Row);
    }

    [Fact]
    public void TheBarAndTheDotMarkTheQuartilesOfTheBoxPlot()
    {
        var prepared = Prepare(TwoSamples(null));
        var table = prepared.GetTable("layer-1");
        Assert.Equal([3.25, 6.5], table.Values<double>("lowerQuartile"));
        Assert.Equal([5.5, 11], table.Values<double>("median"));
        Assert.Equal([7.75, 15.5], table.Values<double>("upperQuartile"));

        double[] uneven = [0.1, 0.2, 0.4, 0.7, 1.1, 1.6, 2.2, 2.9, 3.7, 4.6, 5.6];
        var violin = Prepare(Plots.Violin(uneven)).GetTable("layer-1");
        var box = Prepare(Plots.BoxPlot(uneven)).GetTable("layer-1");
        foreach (var name in new[] { "lowerQuartile", "median", "upperQuartile" })
        {
            Assert.Equal(box.ExactValues(name), violin.ExactValues(name));
        }

        var page = new Page(prepared);
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(page.Y.ToPosition(3.25 * (i + 1)), page.Bars[i].Max(point => point.Y), 0.001);
            Assert.Equal(page.Y.ToPosition(7.75 * (i + 1)), page.Bars[i].Min(point => point.Y), 0.001);
            FixedTextLayout.CheckPoint(
                new(page.Area.X + (page.Category * (i + 0.5)), page.Y.ToPosition(5.5 * (i + 1))), page.Dots[i]);
        }
    }

    [Fact]
    public void FewerThanTenValuesAreDrawnAsPoints()
    {
        string[] keys = [.. Enumerable.Repeat("nine", 9), .. Enumerable.Repeat("ten", 10)];
        double[] values = [.. _values[..9], .. _values];
        var prepared = Prepare(Plots.Violin(keys, values));
        var table = prepared.GetTable("layer-1");
        Assert.Equal(["points", "density"], table.Values<string>("shape"));
        Assert.Equal([9, 10], table.Values<int>("count"));
        Assert.Equal("NaN", table.ExactValues("bandwidth")[0]);
        Assert.Equal("NaN", table.ExactValues("width")[0]);
        Assert.True(table.Values<DensityCurve>("density")[0].Points.IsEmpty);
        Assert.Throws<ArgumentException>(() => table.Values<double>("density"));
        Assert.Throws<ArgumentException>(() => table.ExactValues("density"));
        Assert.Equal([5, 5.5], table.Values<double>("median"));
        Assert.Equal(Enumerable.Range(9, 10), table.SourceRows[1]);
        Assert.Contains("1 shape, 1 category as points, 19 observations", prepared.Summary, StringComparison.Ordinal);

        var page = new Page(prepared);
        Assert.Single(page.Shapes);
        Assert.Equal(10, page.Dots.Length);
        for (var i = 0; i < 9; i++)
        {
            FixedTextLayout.CheckPoint(new(page.Area.X + (page.Category / 2), page.Y.ToPosition(values[i])), page.Dots[^(i + 1)]);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0.5)]
    public void EqualValuesAreDrawnAsPointsWhateverTheBandwidth(double? bandwidth)
    {
        var options = new ViolinOptions { Density = new() { Bandwidth = bandwidth } };
        var prepared = Prepare(Plots.Violin(Enumerable.Repeat(4, 12).ToArray(), options));
        Assert.Equal(["points"], prepared.GetTable("layer-1").Values<string>("shape"));
        Assert.Contains("equal areas, linear quartiles), 0 shapes, 1 category as points, 12 observations", prepared.Summary, StringComparison.Ordinal);
        var page = new Page(prepared);
        Assert.Empty(page.Shapes);
        Assert.Equal(12, page.Dots.Length);
    }

    [Fact]
    public void RepeatedValuesInASmallSampleStayVisible()
    {
        var zeros = Prepare(Plots.Violin([0, 0, 0, 0, 0, 1, 1, 1, 1]));
        var ones = Prepare(Plots.Violin([0, 0, 0, 0, 1, 1, 1, 1, 1]));
        Assert.NotEqual(Pixels(zeros), Pixels(ones));

        var page = new Page(zeros);
        Assert.Equal(9, page.Dots.Distinct().Count());
        var center = page.Area.X + (page.Category / 2);
        foreach (var (value, count) in new[] { (0, 5), (1, 4) })
        {
            var row = page.Dots.Where(dot => Math.Abs(dot.Y - page.Y.ToPosition(value)) < 0.001).ToArray();
            Assert.Equal(count, row.Length);
            Assert.Equal(center, row.Average(dot => dot.X), 0.001);
            Assert.All(row.Zip(row.Skip(1)), pair => Assert.True(pair.Second.X - pair.First.X >= 6, "Neighboring points overlap."));
        }
    }

    [Fact]
    public void ALongRowOfEqualValuesStaysInItsCategory()
    {
        string[] keys = [.. Enumerable.Repeat("many", 400), "one"];
        var page = new Page(Prepare(Plots.Violin(keys, [.. Enumerable.Repeat(4, 400), 4])));
        var center = page.Area.X + (page.Category / 2);
        Assert.Equal(401, page.Dots.Distinct().Count());
        Assert.All(page.Dots[..400], dot => Assert.InRange(dot.X, center - (0.4 * page.Category), center + (0.4 * page.Category)));
        Assert.Equal(page.Area.X + (1.5 * page.Category), page.Dots[400].X, 0.001);
    }

    [Fact]
    public void AFixedBandwidthAppliesToEveryCategory()
    {
        var prepared = Prepare(TwoSamples(new() { Density = new() { Bandwidth = 0.75 } }));
        Assert.Equal([0.75, 0.75], prepared.GetTable("layer-1").Values<double>("bandwidth"));
        Assert.Contains("equal areas, bandwidth 0.75, linear", prepared.Summary, StringComparison.Ordinal);

        // The rule follows the values of each category.
        Assert.Contains("Sheather-Jones bandwidth",
            Prepare(TwoSamples(new() { Density = new() { Rule = BandwidthRule.SheatherJones } })).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSummaryTellsCloseBandwidthsApart()
    {
        string[] keys = [.. Enumerable.Repeat("A", 10), .. Enumerable.Repeat("B", 10)];
        double[] values = [.. _values, .. _values.Select(value => 1.0001 * value)];
        Assert.Contains("Silverman bandwidth 1.7193 to 1.7195,", Prepare(Plots.Violin(keys, values)).Summary, StringComparison.Ordinal);
        Assert.Contains(
            "Silverman bandwidth 1.719,", Prepare(Plots.Violin(keys, [.. _values, .. _values])).Summary, StringComparison.Ordinal);

        // The caller chose this number, so it is not rounded.
        var options = new ViolinOptions { Density = new() { Bandwidth = 0.123456789 } };
        Assert.Contains("equal areas, bandwidth 0.123456789,", Prepare(Plots.Violin(_values, options)).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnusedLevelKeepsItsPlaceAndIncompleteRowsAreRecorded()
    {
        var levels = CategorySet.CreateOrdered(40, 10, 70);
        var keys = Column.FromSeries(Series.Create([.. Enumerable.Repeat(70, 11), .. Enumerable.Repeat(40, 10)], "route", levels));
        var values = Column.Copy<double>([.. _values, double.NaN, .. _values]);
        Assert.Equal(10, Assert.Single(Problems(Plots.Violin(keys, values))).Row);

        var prepared = Prepare(Plots.Violin(keys, values, MissingValues.Omit));
        var table = prepared.GetTable("layer-1");
        Assert.Equal([40, 70], table.Values<int>("category"));
        Assert.Equal([10], table.OmittedRows);
        Assert.Contains("40, 10, 70", prepared.Summary, StringComparison.Ordinal);
        Assert.EndsWith("20 observations, 1 omitted.", prepared.Summary, StringComparison.Ordinal);
        var page = new Page(prepared, categories: 3);
        Assert.Equal([0.5, 2.5], page.Dots.Select(dot => Math.Round((dot.X - page.Area.X) / page.Category, 3)));
    }

    [Fact]
    public void NoObservationsGiveAnEmptyTable()
    {
        var prepared = Prepare(Plots.Violin(Array.Empty<double>()));
        Assert.True(prepared.IsEmpty);
        Assert.Empty(prepared.GetTable("layer-1").Values<double>("bandwidth"));
        Assert.Contains("0 shapes, 0 categories as points, 0 observations", prepared.Summary, StringComparison.Ordinal);
        FixedTextLayout.Create(prepared);
    }

    [Fact]
    public void TheLimitsOfTheAxisCutTheShapeWithoutChangingTheTable()
    {
        var axis = Axis.Linear(new Range<double>(3.3, 5));
        var whole = Prepare(Plots.Violin(_values));
        var prepared = Prepare(Plots.Violin(_values).WithY(axis));
        Assert.Equal(whole.GetTable("layer-1").ExactValues("width"), prepared.GetTable("layer-1").ExactValues("width"));

        var page = new Page(prepared);
        var shape = Assert.Single(page.Shapes);
        Assert.Equal(page.Area.Bottom, shape.Max(point => point.Y), 0.001);
        Assert.Equal(page.Area.Y, shape.Min(point => point.Y), 0.001);

        // A straight line between two points of the curve is off by less than 1e-5 of the peak here.
        var half = 0.4 * page.Category / Peak * _values.Average(x => Normal(3.3, x, Bandwidth));
        Assert.Equal(page.Area.X + (page.Category / 2) + half, shape[0].X, WidthTolerance);

        // The bar reaches both edges. The median is above the axis.
        Assert.Equal(page.Area.Bottom, page.Bars[0].Max(point => point.Y), 0.001);
        Assert.Equal(page.Area.Y, page.Bars[0].Min(point => point.Y), 0.001);
        Assert.Empty(page.Dots);

        var beyond = new Page(Prepare(Plots.Violin(_values).WithY(Axis.Linear(new Range<double>(50, 60)))));
        Assert.Empty(beyond.Shapes);
        Assert.Empty(beyond.Dots);
    }

    [Fact]
    public void ALongTailGivesNoWarningAboutPrecision()
    {
        // The curve leaves out the gap, and its widths there are too small to change a position on the page.
        var prepared = Prepare(Plots.Violin([-1e4, .. _values]));
        FixedTextLayout.Create(prepared);
        Assert.Single(new Page(prepared).Shapes);
    }

    [Fact]
    public void InvalidDataAndAxesFailPreparation()
    {
        var infinite = Plots.Violin(Column.Copy<double>([1, double.PositiveInfinity]), MissingValues.Omit);
        Assert.Equal(1, Assert.Single(Problems(infinite)).Row);
        Assert.Equal(PlotDiagnosticCode.AxisTypeMismatch, Assert.Single(Problems(Plots.Violin(["A"]))).Code);
        foreach (var axis in new[] { Axis.Log10(), Axis.SquareRoot() })
        {
            var problem = Assert.Single(Problems(Plots.Violin(_values).WithY(axis)));
            Assert.Equal((PlotDiagnosticCode.AxisTypeMismatch, "y"), (problem.Code, problem.Channel));
        }

        // These integers differ, but every one of them is the same double.
        long[] neighbors = [.. Enumerable.Range(0, 10).Select(i => (1L << 53) + (i % 2))];
        var close = Assert.Single(Problems(Plots.Violin(neighbors)));
        Assert.Equal(PlotDiagnosticCode.InvalidData, close.Code);
        Assert.Contains("category 'Sample'", close.Message, StringComparison.Ordinal);

        var narrow = new ViolinOptions { Density = new() { Bandwidth = 1e-15 } };
        Assert.Equal(PlotDiagnosticCode.InvalidData, Assert.Single(Problems(Plots.Violin(_values, narrow))).Code);
    }

    [Fact]
    public void InvalidArgumentsFailAtTheCall()
    {
        Assert.Throws<ArgumentNullException>("categories", () => Mark.Violin((string[])null!, [1]));
        Assert.Throws<ArgumentNullException>("values", () => Plots.Violin(["A"], (int[])null!));
        Assert.Throws<ArgumentException>("categories", () => Mark.Violin(["A"], [1, 2]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Mark.Violin(Column.Copy([1]), (MissingValues)9));
        Assert.Throws<ArgumentOutOfRangeException>("options", () => Mark.Violin([1], new ViolinOptions { Scale = (ViolinScale)9 }));
        Assert.Throws<ArgumentNullException>("options", () => Mark.Violin([1], new ViolinOptions { Density = null! }));
        Assert.Throws<ArgumentOutOfRangeException>("options", () => Mark.Violin([1], new ViolinOptions { Density = new() { Bandwidth = 0 } }));
        Assert.Throws<ArgumentOutOfRangeException>(
            "options", () => Mark.Violin([1], new ViolinOptions { Density = new() { Lower = 1, Upper = 0 } }));
    }

    [Fact]
    public void LayersAreEqualWhenTheirOptionsAre()
    {
        Assert.Equal(Mark.Violin(_shares, _unitInterval), Mark.Violin(_shares, new() { Density = new() { Lower = 0, Upper = 1 } }));
        Assert.Equal(Mark.Violin(_shares), Mark.Violin(_shares, new ViolinOptions()));
        Assert.NotEqual(Mark.Violin(_shares), Mark.Violin(_shares, _unitInterval));
    }

    [Fact]
    public void ALaterChangeToTheArraysChangesNothing()
    {
        double[] values = [.. _values];
        var layer = Mark.Violin(values);
        values[0] = 100;
        Assert.Equal(Mark.Violin(_values), layer);
    }

    [Fact]
    public void TheLegendShowsAFillForShapesAndAPointForPoints()
    {
        var panel = Panel.Create(Mark.Violin(_values).WithTitle("Shape"), Mark.Violin([1.0, 2]).WithTitle("Points"));
        var entries = LegendEntry.Group(Prepare(panel).Panels[0].Layers);
        Assert.Equal([(true, false, false), (false, false, true)],
            entries.Select(entry => (entry.Fills, entry.Lined is not null, entry.Pointed is not null)));
    }

    [Fact]
    public void AnEmptyViolinLayerHasASampleInTheLegend()
    {
        var empty = Mark.Violin(Column.Copy([double.NaN]), MissingValues.Omit).WithTitle("Empty");
        var entries = LegendEntry.Group(Prepare(Panel.Create(empty, Mark.Violin(_values).WithTitle("Full"))).Panels[0].Layers);
        Assert.Equal(["Empty", "Full"], entries.Select(entry => entry.Layer.Title));
        Assert.All(entries, entry => Assert.True(entry.Fills));
    }

    [Fact]
    public void AReportKeepsACategoryColumnOfCurves()
    {
        var curve = KernelDensity.Estimate<int>([1, 2, 3]);
        var content = Figure.Single(Panel.Create(Mark.Counts(Column.Copy([curve, curve])))).ToContent(ContentOptions.Default);
        var image = Assert.IsType<ImageBlock>(Assert.Single(content.Blocks));
        var table = Assert.IsType<TableBlock>(Assert.Single(image.Data.Blocks));
        Assert.Equal(["category", "count"], table.Columns.Select(column => column.Text.ToString()));
    }

    [Fact]
    public void AReportLeavesOutTheCurves()
    {
        var content = Figure.Single(TwoSamples(null)).ToContent(ContentOptions.Default);
        var image = Assert.IsType<ImageBlock>(Assert.Single(content.Blocks));
        var table = Assert.IsType<TableBlock>(Assert.Single(image.Data.Blocks));
        Assert.Equal(
            ["category", "count", "shape", "scale", "bandwidth", "width", "method", "lowerQuartile", "median", "upperQuartile"],
            table.Columns.Select(column => column.Text.ToString()));
    }

    [Theory]
    [InlineData(PlotTheme.Light)]
    [InlineData(PlotTheme.Dark)]
    public void ABitmapShowsTheFillTheBarAndTheDot(PlotTheme theme)
    {
        var layout = FixedTextLayout.Create(Figure.Single(Plots.Violin(_values)).WithTheme(theme).Prepare(TestContext.Current.CancellationToken));
        using var bitmap = Rasterizer.Render(layout.Picture, cancellationToken: TestContext.Current.CancellationToken);
        var (area, y) = (layout.Panels[0].PlotArea, layout.Panels[0].Y!);
        var center = area.X + (area.Width / 2);
        var (ink, background) = (PanelPainter.Ink(theme), PanelPainter.Background(theme));
        Assert.Equal(background, At(center, 5.5));
        Assert.Equal(ink, At(center, 7));
        Assert.Equal(background, At(center + (0.45 * area.Width), 5.5));
        var fill = At(center + (0.3 * area.Width), 5.5);
        Assert.NotEqual(background, fill);
        Assert.NotEqual(ink, fill);
        Assert.Equal(fill, At(center - (0.3 * area.Width), 5.5));

        Rgba32 At(double x, double value)
        {
            var row = bitmap.GetRowSpan((int)y.ToPosition(value));
            var start = 4 * (int)x;
            return new(row[start], row[start + 1], row[start + 2], row[start + 3]);
        }
    }

    // The SVG text of two pictures can differ in the order of their points alone.
    private static byte[] Pixels(PreparedFigure figure)
    {
        using var bitmap = Rasterizer.Render(
            FixedTextLayout.Create(figure).Picture, cancellationToken: TestContext.Current.CancellationToken);
        var pixels = new List<byte>();
        for (var row = 0; row < bitmap.Height; row++)
        {
            pixels.AddRange(bitmap.GetRowSpan(row));
        }

        return [.. pixels];
    }

    private static Panel TwoSamples(ViolinOptions? options)
    {
        string[] keys = [.. Enumerable.Repeat("A", 10), .. Enumerable.Repeat("B", 10)];
        return Plots.Violin(keys, [.. _values, .. _values.Select(value => 2 * value)], options);
    }

    private static PreparedFigure Prepare(Panel panel) => Figure.Single(panel).Prepare();

    private static ImmutableArray<PlotDiagnostic> Problems(Panel panel)
    {
        Assert.False(Figure.Single(panel).TryPrepare(out _, out var problems));
        return problems;
    }

    private static double Normal(double x, double mean, double deviation) =>
        Math.Exp(-0.5 * (x - mean) * (x - mean) / (deviation * deviation)) / (deviation * Math.Sqrt(2 * Math.PI));

    private static double Width(PointD[] shape) => shape.Max(point => point.X) - shape.Min(point => point.X);

    private static double Area(PointD[] shape)
    {
        var twice = 0.0;
        for (var i = 0; i < shape.Length; i++)
        {
            var (a, b) = (shape[i], shape[(i + 1) % shape.Length]);
            twice += (a.X * b.Y) - (b.X * a.Y);
        }

        return Math.Abs(twice) / 2;
    }

    /// <summary>A violin plot read back from an SVG file of 640 by 480.</summary>
    private sealed class Page
    {
        public Page(PreparedFigure figure, int? categories = null)
        {
            var layout = FigureLayout.Create(
                figure, new(640, 480), new FixedTextMeasurer(), out var problems, TestContext.Current.CancellationToken);
            Assert.Empty(problems);
            Area = layout!.Panels[0].PlotArea;
            Y = layout.Panels[0].Y!;
            Category = Area.Width / (categories ?? figure.GetTable("layer-1").SourceRows.Length);
            Unit = Math.Abs(Y.ToPosition(1) - Y.ToPosition(0));

            // The page comes first. Then come the shapes and the bars. All of them have a fill and no stroke.
            var root = XDocument.Parse(SvgFile.Write(layout.Picture)).Root!;
            var paths = root.Elements().Where(element => element.Name.LocalName == "path" && element.Attribute("stroke") is null).Skip(1)
                .Select(element => element.Attribute("d")!.Value.Split('M', StringSplitOptions.RemoveEmptyEntries)
                    .Select(part => SvgFile.ReadPart(part.TrimEnd('Z'))).ToArray())
                .ToArray();
            Shapes = paths.ElementAtOrDefault(0) ?? [];
            Bars = paths.ElementAtOrDefault(1) ?? [];
            Dots = [.. root.Descendants().Where(element => element.Name.LocalName == "use")
                .Select(element => new PointD((double)element.Attribute("x")!, (double)element.Attribute("y")!))];
        }

        public RectD Area { get; }

        public PlotScale Y { get; }

        /// <summary>Gets the width of a category on the page.</summary>
        public double Category { get; }

        /// <summary>Gets the length of one data unit on the page.</summary>
        public double Unit { get; }

        public PointD[][] Shapes { get; }

        public PointD[][] Bars { get; }

        public PointD[] Dots { get; }
    }
}
