// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;

namespace Axiotypic.Plot.Tests;

public class BandTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AnAreaCrossesItsBaselineWithoutFillingTheSpaceBetweenLobes()
    {
        var layer = Mark.Area([0, 4], [6, 14], 10).WithColor(Colors.Blue).WithOpacity(0.5);
        var panel = Panel.Create(layer)
            .WithX(Axis.Linear(new Range<int>(1, 3)).Reverse())
            .WithY(Axis.Linear(new Range<int>(8, 12)).Reverse());
        var layout = Layout(Figure.Single(panel).Prepare(Token));
        var area = layout.Panels[0].PlotArea;
        var path = Assert.Single(BlueFills(layout));
        Check(path.Attribute("d")!.Value.TrimStart('M'), At(1, 8), At(3, 12), At(3, 10), At(1, 10));

        using var bitmap = Rasterizer.Render(layout.Picture, cancellationToken: TestContext.Current.CancellationToken);
        Pixel(1.25, 9, [127, 127, 255, 255]);
        Pixel(2.75, 11, [127, 127, 255, 255]);
        Pixel(1.25, 11, [255, 255, 255, 255]);
        Pixel(2.75, 9, [255, 255, 255, 255]);
        Pixel(2, 11, [255, 255, 255, 255]);

        PointD At(double x, double y) => new(area.X + (area.Width * (3 - x) / 2), area.Y + (area.Height * (y - 8) / 4));

        void Pixel(double x, double y, byte[] expected)
        {
            var point = At(x, y);
            Assert.Equal<byte>(expected, bitmap.GetRowSpan((int)point.Y).Slice(4 * (int)point.X, 4));
        }
    }

    [Fact]
    public void ClippedAreaPreservesTheCrossingOnALogarithmicAxis()
    {
        var layer = Mark.Area([0, 4], [1, 100], 10).WithColor(Colors.Blue);
        var panel = Panel.Create(layer).WithX(Axis.Linear(new Range<int>(1, 3))).WithY(Axis.Log10().WithMargin(0));
        var layout = Layout(Figure.Single(panel).Prepare(Token));
        var area = layout.Panels[0].PlotArea;
        var middle = area.Y + (area.Height / 2);
        var path = Assert.Single(BlueFills(layout));
        Check(path.Attribute("d")!.Value.TrimStart('M'),
            new(area.X, middle + (area.Height / 4)), new(area.Right, middle - (area.Height / 4)),
            new(area.Right, middle), new(area.X, middle));
    }

    [Fact]
    public void AreaPrecisionWarningsIdentifyTheObservationAfterAGap()
    {
        // The last x coincides with its neighbor on the page. Its height rounds to the baseline.
        var panel = Plots.Area([0, 1, 2], [double.NaN, 1, double.Epsilon], 0.0)
            .WithX(Axis.Linear(new Range<double>(-1e30, 1e30)));
        var layout = FigureLayout.Create(Figure.Single(panel).Prepare(Token), new(640, 480), new FixedTextMeasurer(),
            out var diagnostics, TestContext.Current.CancellationToken);
        Assert.NotNull(layout);
        Assert.Equal(["x", "y"], diagnostics.Select(warning => warning.Channel));
        Assert.All(diagnostics, warning =>
        {
            Assert.Equal(PlotDiagnosticCode.PrecisionLoss, warning.Code);
            Assert.Equal(2, warning.Row);
        });
    }

    [Fact]
    public void CoincidentAreaBaselinesHaveNoSourceRow()
    {
        var panel = Panel.Create(Mark.Area([0, 1], [1.0, 1], 0.0), Mark.Area([0, 1], [1.0, 1], double.Epsilon));
        var layout = FigureLayout.Create(Figure.Single(panel).Prepare(Token), new(640, 480), new FixedTextMeasurer(),
            out var diagnostics, TestContext.Current.CancellationToken);
        Assert.NotNull(layout);
        var warning = Assert.Single(diagnostics);
        Assert.Equal(PlotDiagnosticCode.PrecisionLoss, warning.Code);
        Assert.Equal("y", warning.Channel);
        Assert.Null(warning.Row);
    }

    [Fact]
    public void AreaGapsSeparateRunsAndOnlyCompletePairsContributeToLimits()
    {
        var x = Column.FromNullable<int>([0, 1, null, 3, 4, 5, 6]);
        var y = Column.FromNullable<int>([1, 4, -100, 3, 2, null, 3]);
        var layer = Mark.Area(x, y, 5);
        Assert.Equal(layer, FSharp.Mark.areaColumns(5, x, y));
        var prepared = Figure.Single(Panel.Create(layer.WithColor(Colors.Blue))).Prepare(Token);
        Assert.Equal("X from -0.3 to 6.3. Y from 0.8 to 5. layer-1 (area to baseline 5), 5 observations, 2 omitted.", prepared.Summary);
        var table = prepared.GetTable("layer-1");
        Assert.Equal([2, 5], table.OmittedRows);
        Assert.Equal([0, 1, 3, 4, 6], table.SourceRows.Select(rows => Assert.Single(rows)));
        Assert.Equal([1, 4, 3, 2, 3], table.Values<int>("y"));
        Assert.Equal([5, 5, 5, 5, 5], table.Values<int>("baseline"));
        var path = Assert.Single(BlueFills(Layout(prepared)));
        Assert.Equal(2, path.Attribute("d")!.Value.Count(c => c == 'Z'));
    }

    [Fact]
    public void EmptySingletonAndFlatAreasHaveNoFill()
    {
        var empty = Figure.Single(Plots.Area([0], [double.NaN], 99.0)).Prepare(Token);
        Assert.True(empty.IsEmpty);
        Assert.Empty(empty.GetTable("layer-1").Values<double>("baseline"));
        Assert.Contains("area to baseline 99", empty.Summary, StringComparison.Ordinal);

        const long first = 1L << 53;
        long[] heights = [first + 1];
        var layer = Mark.Area([0], heights, first);
        heights[0] = 0;
        var prepared = Figure.Single(Panel.Create(layer.WithColor(Colors.Blue))).Prepare(Token);
        Assert.Equal([first + 1], prepared.GetTable("layer-1").Values<long>("y"));
        Assert.Empty(BlueFills(Layout(prepared)));
        var flat = Mark.Area([first, first + 1], [first + 1, first + 1], first + 1).WithColor(Colors.Blue);
        var exact = Figure.Single(Panel.Create(flat)).Prepare(Token);
        Assert.Contains("area to baseline 9007199254740993", exact.Summary, StringComparison.Ordinal);
        Assert.Empty(BlueFills(Layout(exact)));
    }

    [Fact]
    public void AreaRejectsInvalidBaselinesPositionsAndScales()
    {
        Assert.Throws<ArgumentException>("y", () => Mark.Area([0], [1, 2], 0));
        Assert.Throws<ArgumentException>("baseline", () => Mark.Area([0], ["a"], "b"));
        Assert.Throws<ArgumentException>("baseline", () => Mark.Area([0], [1.0], double.NaN));
        Assert.Throws<ArgumentException>("baseline", () => Mark.Area([0], [1.0], double.PositiveInfinity));
        Assert.Throws<InvalidOperationException>(() => Mark.Area([0], [1], 0).WithLineWidth(2));
        var log = Plots.Area([0, 1], [double.NaN, 2], 0.0).WithY(Axis.Log10());
        Assert.False(Figure.Single(log).TryPrepare(out _, out var diagnostics));
        var fault = Assert.Single(diagnostics);
        Assert.Equal("y", fault.Channel);
        Assert.Equal("layer-1", fault.Layer);
        Assert.Null(fault.Row);
        var repeated = Plots.Area([1, 2, 1], [1, double.NaN, 2], 0.0);
        Assert.False(Figure.Single(repeated).TryPrepare(out _, out diagnostics));
        Assert.Equal(2, Assert.Single(diagnostics).Row);
    }

    [Fact]
    public void AreaAcceptsIncreasingUtcInstants()
    {
        var start = DateTimeOffset.UnixEpoch;
        var area = Mark.Area([start, start.AddDays(1)], [1, 3], 2).WithColor(Colors.Blue);
        var prepared = Figure.Single(Panel.Create(area).WithX(Axis.Utc())).Prepare(Token);
        Assert.Single(BlueFills(Layout(prepared)));
        Assert.Equal([start, start.AddDays(1)], prepared.GetTable("layer-1").Values<DateTimeOffset>("x"));
    }

    [Theory]
    [InlineData(IntervalKind.MeanConfidence, IntervalCoverage.Pointwise, "pointwise confidence band for the mean")]
    [InlineData(IntervalKind.Prediction, IntervalCoverage.Simultaneous, "simultaneous prediction band")]
    [InlineData(IntervalKind.Credible, IntervalCoverage.Pointwise, "pointwise credible band")]
    public void IntervalDescribesTheBoundsWithoutChangingTheirGeometry(IntervalKind kind, IntervalCoverage coverage, string label)
    {
        var interval = new BandInterval(kind, 0.975, coverage);
        var x = Column.Copy<int>([0, 1, 2, 3, 4]);
        var lower = Column.FromNullable<int>([1, 2, null, 2, 1]);
        var upper = Column.Copy<int>([5, 6, 99, 6, 5]);
        var ordinary = Prepare(Mark.Band(x, lower, upper));
        Assert.Equal(Mark.Band(x, lower, upper, interval), FSharp.Mark.uncertaintyBandColumns(interval, x, lower, upper));
        var labeled = Prepare(Mark.Band(x, lower, upper, interval));
        var table = labeled.GetTable("limits");
        Assert.Null(ordinary.GetTable("limits").Interval);
        Assert.Equal(new BandInterval(kind, 0.975, coverage), table.Interval);
        Assert.Contains($"Forecast ({label}, level 0.975), 4 intervals, 1 omitted.", labeled.Summary, StringComparison.Ordinal);
        Assert.Equal([2], table.OmittedRows);
        Assert.Equal([0, 1, 3, 4], table.SourceRows.Select(rows => Assert.Single(rows)));
        Assert.Equal([5, 6, 6, 5], table.Values<int>("upper"));
        Assert.Equal(Path(ordinary), Path(labeled));

        // The band has two closed runs. The legend swatch has only one.
        static string Path(PreparedFigure figure) =>
            Assert.Single(BlueFills(Layout(figure)), fill => fill.Attribute("d")?.Value.Count(c => c == 'Z') == 2).Attribute("d")!.Value;

        static PreparedFigure Prepare(Layer band) =>
            Figure.Single(Panel.Create(band.WithKey("limits").WithTitle("Forecast").WithColor(Colors.Blue).WithOpacity(0.4))
                .WithX(Axis.Linear(new Range<double>(0.5, 3.5)).Reverse())
                .WithY(Axis.Linear(new Range<int>(2, 5)).Reverse())).Prepare();
    }

    [Fact]
    public void IntervalSurvivesEmptyAndExactSingleRowTables()
    {
        var interval = new BandInterval(IntervalKind.Credible, 0.9, IntervalCoverage.Simultaneous);
        var empty = Mark.Band(Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>(), interval);
        var prepared = Figure.Single(Panel.Create(empty)).Prepare(Token);
        Assert.True(prepared.IsEmpty);
        Assert.Equal(interval, prepared.GetTable("layer-1").Interval);
        Assert.Contains("simultaneous credible band, level 0.9", prepared.Summary, StringComparison.Ordinal);

        const long first = 1L << 53;
        long[] upper = [first + 1];
        var layer = Mark.Band([0], [first], upper, interval);
        upper[0] = 0;
        var table = Figure.Single(Panel.Create(layer)).Prepare(Token).GetTable("layer-1");
        Assert.Equal([first + 1], table.Values<long>("upper"));
        Assert.Equal(interval, table.Interval);
        Assert.NotEqual(layer, Mark.Band([0], [first], [first + 1]));
    }

    [Fact]
    public void IntervalRejectsUnknownKindsCoverageAndInvalidLevels()
    {
        foreach (var level in new[] { 0, 1, -0.1, 1.1, double.NaN, double.NegativeInfinity, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("level",
                () => new BandInterval(IntervalKind.Prediction, level, IntervalCoverage.Pointwise));
        }

        Assert.Throws<ArgumentOutOfRangeException>("kind", () => new BandInterval((IntervalKind)99, 0.9, IntervalCoverage.Pointwise));
        Assert.Throws<ArgumentOutOfRangeException>("coverage", () => new BandInterval(IntervalKind.Credible, 0.9, (IntervalCoverage)99));
        Assert.Throws<ArgumentNullException>("interval", () => Mark.Band([0], [1], [2], null!));
        var x = Column.Copy<int>([0]);
        Assert.Throws<ArgumentNullException>("interval", () => Mark.Band(x, x, x, null!));
    }

    [Fact]
    public void AGapLeavesTwoClosedRegionsAndTheOriginalRowNumbers()
    {
        var prepared = Figure.Single(Panel.Create(BrokenBand()).WithoutMargins()).Prepare(Token);
        Assert.Equal("X from 0 to 4. Y from 1 to 6. limits (band), 4 intervals.", prepared.Summary);
        var table = prepared.GetTable("limits");
        Assert.Equal([2], table.OmittedRows);
        Assert.Equal([0, 1, 3, 4], table.SourceRows.Select(rows => Assert.Single(rows)));
        Assert.Equal([0, 1, 3, 4], table.Values<int>("position"));
        Assert.Equal([1, 2, 2, 1], table.Values<int>("lower"));
        Assert.Equal([5, 6, 6, 5], table.Values<int>("upper"));

        var layout = Layout(prepared);
        var area = layout.Panels[0].PlotArea;
        var path = Assert.Single(BlueFills(layout));
        Assert.Equal("0.502", path.Attribute("fill-opacity")?.Value);
        var runs = path.Attribute("d")!.Value.Split('M', StringSplitOptions.RemoveEmptyEntries);
        Assert.Collection(runs,
            run => Check(run, At(0, 1), At(1, 2), At(1, 6), At(0, 5)),
            run => Check(run, At(3, 2), At(4, 1), At(4, 5), At(3, 6)));

        PointD At(int x, int y) => new(area.X + (area.Width * x / 4), area.Bottom - (area.Height * (y - 1) / 5));
    }

    [Fact]
    public void EveryMissingChannelBreaksTheBand()
    {
        var band = Mark.Band(
            Column.FromNullable<int>([0, null, 1, 2, 3, 4, 5]),
            Column.FromNullable<int>([0, -10, 0, null, 0, -10, 0]),
            Column.FromNullable<int>([1, 10, 1, 10, 1, null, 1]));
        var prepared = Figure.Single(Panel.Create(band.WithColor(Colors.Blue))).Prepare(Token);
        Assert.Equal([1, 3, 5], prepared.GetTable("layer-1").OmittedRows);
        Assert.Equal("X from -0.25 to 5.25. Y from -0.05 to 1.05. layer-1 (band), 4 intervals.", prepared.Summary);
        Assert.Empty(BlueFills(Layout(prepared)));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(1)]
    public void RepeatedAndDecreasingPositionsAreInvalidEvenAcrossAGap(int last)
    {
        var band = Mark.Band([2, 3, last], [0, double.NaN, 2], [1.0, 2, 3]).WithKey("limits");
        var panel = Panel.Create(band).WithX(Axis.Linear().Reverse());
        Assert.False(Figure.Single(panel).TryPrepare(out _, out var diagnostics));
        var fault = Assert.Single(diagnostics);
        Assert.Equal(PlotDiagnosticCode.InvalidData, fault.Code);
        Assert.Equal("limits", fault.Layer);
        Assert.Equal("x", fault.Channel);
        Assert.Equal(2, fault.Row);
    }

    [Fact]
    public void BoundsMustBeOrderedAtTheOriginalPrecision()
    {
        const long first = 1L << 53;
        var band = Mark.Band([0, 1], [first, first + 1], [first + 1, first]);
        Assert.False(Figure.Single(Panel.Create(band)).TryPrepare(out _, out var diagnostics));
        var fault = Assert.Single(diagnostics);
        Assert.Equal(PlotDiagnosticCode.InvalidData, fault.Code);
        Assert.Equal("y", fault.Channel);
        Assert.Equal(1, fault.Row);
    }

    [Fact]
    public void AZeroWidthBandKeepsEachExactIntervalButHasNoFill()
    {
        const long first = 1L << 53;
        long[] positions = [first, first + 1, first + 2];
        var band = Mark.Band(positions, [1, 5, 3], [1, 5, 3]).WithColor(Colors.Blue);
        positions[1] = first;
        var prepared = Figure.Single(Panel.Create(band)).Prepare(Token);
        Assert.Equal([first, first + 1, first + 2], prepared.GetTable("layer-1").Values<long>("position"));
        Assert.Empty(BlueFills(Layout(prepared)));
    }

    [Fact]
    public void BandsRequireThreeEquallyLongNumericColumnsAndHaveNoStroke()
    {
        Assert.Throws<ArgumentException>("lower", () => Mark.Band([1, 2], [1], [2, 3]));
        Assert.Throws<InvalidOperationException>(() => BrokenBand().WithLineWidth(2));
        var band = Mark.Band(["a", "b"], [1, 2], [3, 4]);
        Assert.False(Figure.Single(Panel.Create(band)).TryPrepare(out _, out var diagnostics));
        Assert.Equal(PlotDiagnosticCode.AxisTypeMismatch, Assert.Single(diagnostics).Code);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ClippingFindsTheIntersectionsOnAllFourSides(bool reverseX, bool reverseY)
    {
        var band = Mark.Band([0, 4], [0, 4], [2, 6]).WithColor(Colors.Blue);
        var x = Axis.Linear(new Range<int>(1, 3));
        var y = Axis.Linear(new Range<int>(2, 4));
        var panel = Panel.Create(band).WithX(reverseX ? x.Reverse() : x).WithY(reverseY ? y.Reverse() : y);
        var layout = Layout(Figure.Single(panel).Prepare(Token));
        var area = layout.Panels[0].PlotArea;
        var path = Assert.Single(BlueFills(layout));
        Check(path.Attribute("d")!.Value.TrimStart('M'), At(1, 2), At(2, 2), At(3, 3), At(3, 4), At(2, 4), At(1, 3));

        PointD At(int a, int b) => new(
            area.X + (area.Width * (reverseX ? 3 - a : a - 1) / 2),
            area.Y + (area.Height * (reverseY ? b - 2 : 4 - b) / 2));
    }

    [Fact]
    public void AClippedBandCanCrossTheWholePanelFromUnprojectableCoordinates()
    {
        var band = Mark.Band([-double.MaxValue, double.MaxValue], [0, 0], [1, 1]).WithColor(Colors.Blue);
        var panel = Panel.Create(band).WithX(Axis.Linear(new Range<double>(0, 1))).WithoutMargins();
        var layout = Layout(Figure.Single(panel).Prepare(Token));
        var area = layout.Panels[0].PlotArea;
        var path = Assert.Single(BlueFills(layout));
        Check(path.Attribute("d")!.Value.TrimStart('M'),
            new(area.X, area.Bottom), new(area.Right, area.Bottom), new(area.Right, area.Y), new(area.X, area.Y));
    }

    [Fact]
    public void TheLegendUsesTheSameSolidFillAndWarnsWhenOnlyColorDistinguishesBands()
    {
        var first = BrokenBand().WithTitle("First");
        var second = BrokenBand().WithKey("other").WithColor(Colors.Red).WithTitle("Second");
        var prepared = Figure.Single(Panel.Create(first, second)).Prepare(Token);
        var layout = FigureLayout.Create(
            prepared, new(640, 480), new FixedTextMeasurer(), out var diagnostics, TestContext.Current.CancellationToken);
        Assert.NotNull(layout);
        Assert.Equal(PlotDiagnosticCode.IndistinctSeries, Assert.Single(diagnostics).Code);
        Assert.Collection(BlueFills(layout), CheckFill, CheckFill);

        static void CheckFill(XElement path) => Assert.Equal("0.502", path.Attribute("fill-opacity")?.Value);
    }

    [Fact]
    public void ALineOverTheTranslucentBandRemainsVisibleAndTheGapStaysClear()
    {
        var line = Mark.Line(Column.Copy<int>([0, 4]), Column.Copy<int>([3, 3])).WithColor(Colors.Red).WithLineWidth(4);
        var layout = Layout(Figure.Single(Panel.Create(BrokenBand(), line).WithoutMargins()).Prepare(Token));
        var area = layout.Panels[0].PlotArea;
        using var bitmap = Rasterizer.Render(layout.Picture, cancellationToken: TestContext.Current.CancellationToken);
        CheckPixel(0.5, 4, [127, 127, 255, 255]);
        CheckPixel(3.5, 4, [127, 127, 255, 255]);
        CheckPixel(0.5, 1.25, [255, 255, 255, 255]);
        CheckPixel(3.5, 5.75, [255, 255, 255, 255]);
        CheckPixel(2, 4, [255, 255, 255, 255]);

        // Sample the first dash of the line.
        CheckPixel(12 / area.Width, 3, [255, 0, 0, 255]);

        void CheckPixel(double x, double y, byte[] expected)
        {
            var column = (int)(area.X + (area.Width * x / 4));
            var row = (int)(area.Bottom - (area.Height * (y - 1) / 5));
            Assert.Equal<byte>(expected, bitmap.GetRowSpan(row).Slice(4 * column, 4));
        }
    }

    private static Layer BrokenBand() =>
        Mark.Band(
            Column.Copy<int>([0, 1, 2, 3, 4]),
            Column.FromNullable<int>([1, 2, null, 2, 1]),
            Column.Copy<int>([5, 6, 99, 6, 5]))
            .WithKey("limits").WithColor(Colors.Blue).WithOpacity(0.5);

    private static IEnumerable<XElement> BlueFills(PlotLayout layout) =>
        XDocument.Parse(SvgFile.Write(layout.Picture)).Descendants().Where(element => element.Attribute("fill")?.Value == "#0000ff");

    private static void Check(string run, params PointD[] expected)
    {
        Assert.EndsWith("Z", run, StringComparison.Ordinal);
        var vertices = SvgFile.ReadPart(run[..^1]);
        Assert.Equal(expected.Length, vertices.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i].X, vertices[i].X, 0.001);
            Assert.Equal(expected[i].Y, vertices[i].Y, 0.001);
        }
    }

    private static PlotLayout Layout(PreparedFigure prepared)
    {
        var layout = FigureLayout.Create(prepared, new(640, 480), new FixedTextMeasurer(), out _);
        Assert.NotNull(layout);
        return layout;
    }
}
