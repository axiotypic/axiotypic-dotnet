// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;
using Axiotypic.Numerics;

namespace Axiotypic.Plot.Tests;

public class BandTests
{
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
        var prepared = Figure.Single(Panel.Create(empty)).Prepare();
        Assert.True(prepared.IsEmpty);
        Assert.Equal(interval, prepared.GetTable("layer-1").Interval);
        Assert.Contains("simultaneous credible band, level 0.9", prepared.Summary, StringComparison.Ordinal);

        const long first = 1L << 53;
        long[] upper = [first + 1];
        var layer = Mark.Band([0], [first], upper, interval);
        upper[0] = 0;
        var table = Figure.Single(Panel.Create(layer)).Prepare().GetTable("layer-1");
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
        var prepared = Figure.Single(Panel.Create(BrokenBand())).Prepare();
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
        var prepared = Figure.Single(Panel.Create(band.WithColor(Colors.Blue))).Prepare();
        Assert.Equal([1, 3, 5], prepared.GetTable("layer-1").OmittedRows);
        Assert.Equal("X from 0 to 5. Y from 0 to 1. layer-1 (band), 4 intervals.", prepared.Summary);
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
        var prepared = Figure.Single(Panel.Create(band)).Prepare();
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
        var layout = Layout(Figure.Single(panel).Prepare());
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
        var panel = Panel.Create(band).WithX(Axis.Linear(new Range<double>(0, 1)));
        var layout = Layout(Figure.Single(panel).Prepare());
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
        var prepared = Figure.Single(Panel.Create(first, second)).Prepare();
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
        var layout = Layout(Figure.Single(Panel.Create(BrokenBand(), line)).Prepare());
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
