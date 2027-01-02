// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;

namespace Axiotypic.Plot.Tests;

public class RangeTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EachRowDrawsOneIntervalAtItsDeclaredLevel(bool horizontal)
    {
        var levels = CategorySet.CreateOrdered(40, 10, 70);
        var positions = Column.FromSeries(Series.Create([10, 70, 40], "stage", levels));
        var lower = Column.Copy<int>([1, 2, 4]);
        var upper = Column.Copy<int>([3, 2, 7]);
        var layer = horizontal
            ? Mark.RangeX(positions, lower, upper, caps: false)
            : Mark.RangeY(positions, lower, upper, caps: false);
        var values = Axis.Linear().WithMargin(0);
        var panel = Panel.Create(layer);
        var prepared = Figure.Single(horizontal ? panel.WithX(values) : panel.WithY(values)).Prepare(Token);
        var table = prepared.GetTable("layer-1");
        Assert.Equal(["position", "lower", "upper"], table.Names);
        Assert.Equal([10, 70, 40], table.Values<int>("position"));
        Assert.Equal([1, 2, 4], table.Values<int>("lower"));
        Assert.Equal([3, 2, 7], table.Values<int>("upper"));
        Assert.Contains("3 intervals.", prepared.Summary, StringComparison.Ordinal);
        Assert.Contains("40, 10, 70", prepared.Summary, StringComparison.Ordinal);

        var layout = FixedTextLayout.Create(prepared);
        var area = layout.Panels[0].PlotArea;
        var rows = SvgFile.Read(layout.Picture).Lines;
        Assert.Equal(3, rows.Length);
        FixedTextLayout.CheckSegment(rows[0], At(1, 1), At(1, 3));
        FixedTextLayout.CheckSegment(rows[1], At(2, 2), At(2, 2));
        FixedTextLayout.CheckSegment(rows[2], At(0, 4), At(0, 7));

        // The three category centers are 1/6, 3/6 and 5/6 of the way along their axis.
        PointD At(int category, int end)
        {
            var position = (category + 0.5) / 3;
            var share = (end - 1) / 6.0;
            return new(
                area.X + (area.Width * (horizontal ? share : position)),
                area.Bottom - (area.Height * (horizontal ? position : share)));
        }
    }

    [Fact]
    public void MissingCoordinatesLeaveNoTraceInEitherDomain()
    {
        var positions = Column.FromNullable<int>([null, -20, 5, 8, 90]);
        var lower = Column.FromNullable<int>([-10, null, 2, 4, -50]);
        var upper = Column.FromNullable<int>([30, 20, 3, 7, null]);
        var prepared = Figure.Single(Panel.Create(Mark.RangeY(positions, lower, upper, caps: true))).Prepare(Token);
        var table = prepared.GetTable("layer-1");
        Assert.Equal([0, 1, 4], table.OmittedRows);
        Assert.Equal([2, 3], table.SourceRows.Select(rows => Assert.Single(rows)));
        Assert.Equal([5, 8], table.Values<int>("position"));
        Assert.Equal([2, 4], table.Values<int>("lower"));
        Assert.Equal([3, 7], table.Values<int>("upper"));
        Assert.Equal("X from 4.85 to 8.15. Y from 1.75 to 7.25. layer-1 (vertical error bars), 2 intervals.", prepared.Summary);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReversedIntervalsReportTheOriginalRowEvenOnAReversedAxis(bool horizontal)
    {
        const long first = 1L << 53;
        var position = Column.FromNullable<int>([null, 1]);
        var lower = Column.Copy<long>([5, first + 1]);
        var upper = Column.Copy<long>([2, first]);
        var layer = horizontal
            ? Mark.RangeX(position, lower, upper, caps: true)
            : Mark.RangeY(position, lower, upper, caps: true);
        var axis = Axis.Linear().Reverse();
        var panel = Panel.Create(layer.WithKey("bounds")).WithX(axis).WithY(axis);
        Assert.False(Figure.Single(panel).TryPrepare(out _, out var diagnostics));
        var fault = Assert.Single(diagnostics);
        Assert.Equal(PlotDiagnosticCode.InvalidData, fault.Code);
        Assert.Equal("bounds", fault.Layer);
        Assert.Equal(horizontal ? "x" : "y", fault.Channel);
        Assert.Equal(1, fault.Row);
    }

    [Fact]
    public void OnlyRealEndpointsGetCapsWhenTheAxisCutsOrReversesAnInterval()
    {
        var layer = Mark.RangeX([1, 2, 3, 4, 5, 8], [-1, 2, 3, -2, 6, 1], [2, 5, 3, 8, 7, 3], caps: true);
        var panel = Panel.Create(layer).WithX(Axis.Linear(new Range<int>(0, 4)).Reverse()).WithY(Axis.Linear(new Range<int>(0, 5)));
        var prepared = Figure.Single(panel).Prepare(Token);
        Assert.Equal([-1, 2, 3, -2, 6, 1], prepared.GetTable("layer-1").Values<int>("lower"));
        var layout = FixedTextLayout.Create(prepared);
        var area = layout.Panels[0].PlotArea;
        var lines = SvgFile.Read(layout.Picture).Lines;
        // One visible cap on each of the first two rows, one for equal ends and none for the crossing.
        // The last two rows are outside the limits on different axes.
        Assert.Equal(6, lines.Length);
        FixedTextLayout.CheckSegment(lines[0], At(0, 1), At(2, 1));
        FixedTextLayout.CheckSegment(lines[1], At(2, 1, -4), At(2, 1, 4));
        FixedTextLayout.CheckSegment(lines[2], At(2, 2), At(4, 2));
        FixedTextLayout.CheckSegment(lines[3], At(2, 2, -4), At(2, 2, 4));
        FixedTextLayout.CheckSegment(lines[4], At(3, 3, -4), At(3, 3, 4));
        FixedTextLayout.CheckSegment(lines[5], At(0, 4), At(4, 4));

        PointD At(int x, int y, double offset = 0) =>
            new(area.Right - (area.Width * x / 4), area.Bottom - (area.Height * y / 5) + offset);
    }

    [Fact]
    public void BothIntegerNeighborsSurviveCopyingAndReversing()
    {
        const long first = 1L << 53;
        long[] upper = [first + 1];
        var layer = Mark.RangeY([0], [first], upper, caps: true);
        upper[0] = first;
        var prepared = Figure.Single(Panel.Create(layer).WithY(Axis.Linear().Reverse().WithMargin(0))).Prepare(Token);
        Assert.Contains("1 interval.", prepared.Summary, StringComparison.Ordinal);
        Assert.Equal(["9007199254740993"], prepared.GetTable("layer-1").ExactValues("upper"));
        var layout = FixedTextLayout.Create(prepared);
        var area = layout.Panels[0].PlotArea;
        var middle = (area.X + area.Right) / 2;
        var lines = SvgFile.Read(layout.Picture).Lines;
        Assert.Equal(3, lines.Length);
        FixedTextLayout.CheckSegment(lines[0], new(middle, area.Y), new(middle, area.Bottom));
        FixedTextLayout.CheckSegment(lines[1], new(middle - 4, area.Y), new(middle + 4, area.Y));
        FixedTextLayout.CheckSegment(lines[2], new(middle - 4, area.Bottom), new(middle + 4, area.Bottom));
    }

    [Fact]
    public void ARangeWithNoCompleteRowsHasAnEmptyTableAndNoLimits()
    {
        var layer = Mark.RangeY([0, 1], [double.NaN, 4], [2, double.NaN], caps: true);
        var prepared = Figure.Single(Panel.Create(layer)).Prepare(Token);
        Assert.True(prepared.IsEmpty);
        var table = prepared.GetTable("layer-1");
        Assert.Empty(table.Values<int>("position"));
        Assert.Empty(table.SourceRows);
        Assert.Equal([0, 1], table.OmittedRows);
        Assert.Contains("0 intervals.", prepared.Summary, StringComparison.Ordinal);
        var panel = Assert.Single(FixedTextLayout.Create(prepared).Panels);
        Assert.Null(panel.X);
        Assert.Null(panel.Y);
    }

    [Fact]
    public void ARangeWhoseEndsLandOnTheSamePixelStillReportsPrecisionLoss()
    {
        var layer = Mark.RangeX(["stage"], [0.0], [double.Epsilon], caps: false);
        var panel = Panel.Create(layer).WithY(Axis.Category()).WithX(Axis.Linear(new Range<double>(0, 1)));
        var prepared = Figure.Single(panel).Prepare(Token);
        Assert.Equal(["stage"], prepared.GetTable("layer-1").Values<string>("position"));
        var layout = FigureLayout.Create(
            prepared, new(640, 480), new FixedTextMeasurer(), out var diagnostics, TestContext.Current.CancellationToken);
        Assert.NotNull(layout);
        var warning = Assert.Single(diagnostics);
        Assert.Equal(PlotDiagnosticCode.PrecisionLoss, warning.Code);
        Assert.Equal("x", warning.Channel);
        Assert.Equal(0, warning.Row);
    }

    [Fact]
    public void ErrorBarsAndTheirLegendSampleUseTheLayerStroke()
    {
        var layer = Mark.RangeY([1], [2], [3], caps: true).WithTitle("Limits")
            .WithColor(Colors.Red).WithOpacity(0.5).WithLineWidth(4);
        var layout = FixedTextLayout.Create(Figure.Single(Panel.Create(layer)).Prepare(Token));
        var svg = XDocument.Parse(SvgFile.Write(layout.Picture));
        var red = svg.Descendants().Where(e => e.Attribute("stroke")?.Value == "#ff0000");
        Assert.Collection(red, CheckStroke, CheckStroke);

        static void CheckStroke(XElement path)
        {
            Assert.Equal("4", path.Attribute("stroke-width")?.Value);
            Assert.Equal("0.502", path.Attribute("stroke-opacity")?.Value);
        }
    }

    [Fact]
    public void DashedStemsKeepSolidCapsEvenAtEqualBounds()
    {
        // A dotted line starts with a one-unit dash. Its first gap would cut the middle out of an eight-unit cap.
        var bars = Mark.RangeY([1, 2], [1, 2], [3, 2], caps: true)
            .WithColor(Colors.Red).WithOpacity(0.5).WithLineWidth(4).WithDashes(LineDashes.Dotted);
        var panel = Panel.Create(Mark.RuleY(0).WithTitle("Low"), Mark.RuleY(4).WithTitle("High"), bars).WithX(Axis.Linear(new Range<int>(0, 3)));
        var layout = FixedTextLayout.Create(Figure.Single(panel).Prepare(Token));
        var axes = Assert.Single(layout.Panels);
        using var bitmap = Rasterizer.Render(layout.Picture, cancellationToken: TestContext.Current.CancellationToken);
        var center = bitmap.GetRowSpan((int)axes.Y!.ToPosition(2)).Slice(4 * (int)axes.X!.ToPosition(2), 4);
        Assert.Equal<byte>([255, 127, 127, 255], center);

        var svg = XDocument.Parse(SvgFile.Write(layout.Picture));
        var red = svg.Descendants().Where(e => e.Attribute("stroke")?.Value == "#ff0000");
        Assert.Collection(red,
            stem => Assert.Equal("1 6", stem.Attribute("stroke-dasharray")?.Value),
            caps =>
            {
                Assert.Null(caps.Attribute("stroke-dasharray"));
                Assert.Equal("4", caps.Attribute("stroke-width")?.Value);
                Assert.Equal("0.502", caps.Attribute("stroke-opacity")?.Value);
                Assert.Equal(3, caps.Attribute("d")!.Value.Count(c => c == 'M'));
            });
    }

    [Fact]
    public void APlainRangeStillShowsTheEndThatFallsInADashGap()
    {
        // Use the same explicit limits for both layouts so the second interval ends four units into the pattern.
        var first = Draw(2);
        var x = first.Panels[0].X!;
        var end = x.ToPosition(1) + 4;
        var layout = Draw(x.FromPosition<double>(end));
        using var bitmap = Rasterizer.Render(layout.Picture, cancellationToken: TestContext.Current.CancellationToken);
        var pixel = bitmap.GetRowSpan((int)layout.Panels[0].Y!.ToPosition(2)).Slice(4 * (int)end, 4);
        Assert.Equal<byte>([255, 0, 0, 255], pixel);

        static PlotLayout Draw(double upper)
        {
            var range = Mark.RangeX([2], [1.0], [upper], caps: false).WithColor(Colors.Red).WithLineWidth(4).WithDashes(LineDashes.Dotted);
            var panel = Panel.Create(Mark.RuleY(0).WithTitle("Low"), Mark.RuleY(4).WithTitle("High"), range)
                .WithX(Axis.Linear(new Range<int>(0, 3)));
            return FixedTextLayout.Create(Figure.Single(panel).Prepare());
        }
    }

    [Fact]
    public void RangeFactoriesNameTheMissingArray()
    {
        int[] missing = null!;
        Assert.Throws<ArgumentNullException>("positions", () => Mark.RangeX(missing, [0], [1], caps: false));
        Assert.Throws<ArgumentNullException>("lower", () => Mark.RangeY([1], missing, [1], caps: true));
        Assert.Throws<ArgumentNullException>("upper", () => Mark.RangeX([1], [0], missing, caps: true));
    }

    [Fact]
    public void ShapeAndInfiniteValuesFailAtTheSameStagesAsPoints()
    {
        Assert.Throws<ArgumentException>("lower", () => Mark.RangeX([1, 2], [0], [1], caps: true));
        Assert.Throws<ArgumentException>("upper", () => Mark.RangeX([1, 2], [0, 1], [1], caps: true));
        var layer = Mark.RangeY([1, 2], [0, 1], [1, double.PositiveInfinity], caps: false).WithKey("bars");
        Assert.False(Figure.Single(Panel.Create(layer)).TryPrepare(out _, out var diagnostics));
        var fault = Assert.Single(diagnostics);
        Assert.Equal("bars", fault.Layer);
        Assert.Equal("y", fault.Channel);
        Assert.Equal(1, fault.Row);
    }
}
