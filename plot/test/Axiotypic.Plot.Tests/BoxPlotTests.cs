// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;
using Axiotypic.Numerics;

namespace Axiotypic.Plot.Tests;

public class BoxPlotTests
{
    [Fact]
    public void EvenAndOddSamplesUseLinearInterpolationInDeclaredCategoryOrder()
    {
        var levels = CategorySet.CreateOrdered(40, 10, 70);
        var routes = Column.FromSeries(Series.Create([70, 40, 70, 70, 40, 70, 40], "route", levels));
        var values = Column.Copy<int>([7, 2, 3, 9, 6, 5, 1]);
        var prepared = Figure.Single(Plots.BoxPlot(routes, values)).Prepare();
        var table = prepared.GetTable("layer-1");
        Assert.Equal([40, 70], table.Values<int>("category"));
        Assert.Equal([3, 4], table.Values<int>("count"));
        Assert.Equal([QuantileMethod.Linear, QuantileMethod.Linear], table.Values<QuantileMethod>("method"));
        Assert.Equal([1, 4, 6], table.SourceRows[0]);
        Assert.Equal([0, 2, 3, 5], table.SourceRows[1]);
        Assert.Equal([1, 3], table.Values<double>("lowerWhisker"));
        Assert.Equal([1.5, 4.5], table.Values<double>("lowerQuartile"));
        Assert.Equal([2, 6], table.Values<double>("median"));
        Assert.Equal([4, 7.5], table.Values<double>("upperQuartile"));
        Assert.Equal([6, 9], table.Values<double>("upperWhisker"));
        Assert.Contains("40, 10, 70", prepared.Summary, StringComparison.Ordinal);
        Assert.Contains("2 boxes, 7 observations", prepared.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void LinearQuartilesMatchNumericsWhenTheResultsAreRepresentable()
    {
        for (var n = 1; n <= 20; n++)
        {
            var sample = Enumerable.Range(0, n).Select(i => (double)((i * i) % 17)).ToArray();
            var expected = new double[3];
            Stats.Quantiles<double>(sample, expected, QuantileMethod.Linear);
            var table = Figure.Single(Plots.BoxPlot(sample)).Prepare().GetTable("layer-1");
            Assert.Equal(expected[0], Assert.Single(table.Values<double>("lowerQuartile")));
            Assert.Equal(expected[1], Assert.Single(table.Values<double>("median")));
            Assert.Equal(expected[2], Assert.Single(table.Values<double>("upperQuartile")));
        }
    }

    [Fact]
    public void ValuesOnTheFencesAreWhiskersAndTheNextDecimalIsAnOutlier()
    {
        const decimal above = 5.0000000000000000000000000001m;
        decimal[] sample = [above, -3, 0, 1, 1, 2, 2, 5, -4];
        var layer = Mark.BoxPlot(sample).WithKey("wait");
        sample[0] = 5;
        var table = Figure.Single(Panel.Create(layer)).Prepare().GetTable("wait");
        Assert.Equal(["0"], table.ExactValues("lowerQuartile"));
        Assert.Equal(["2"], table.ExactValues("upperQuartile"));
        Assert.Equal(["-3"], table.ExactValues("lowerWhisker"));
        Assert.Equal(["5"], table.ExactValues("upperWhisker"));
        Assert.Equal([0, 8], Assert.Single(table.OutlierRows));
        Assert.Equal([above, -4], Assert.Single(table.Values<ImmutableArray<decimal>>("outliers")));
    }

    [Fact]
    public void InterpolatingBetweenLargeNeighborsKeepsAllTheDigits()
    {
        const long n = 1L << 53;
        var prepared = Figure.Single(Plots.BoxPlot([n + 1, n])).Prepare();
        var table = prepared.GetTable("layer-1");
        Assert.Equal(["9007199254740992.25"], table.ExactValues("lowerQuartile"));
        Assert.Equal(["9007199254740992.5"], table.ExactValues("median"));
        Assert.Equal(["9007199254740992.75"], table.ExactValues("upperQuartile"));
        Assert.Equal(9, SvgFile.Read(Layout(prepared).Picture).Lines.Length);
    }

    [Fact]
    public void RepeatedOutliersKeepTheirRowsEvenWhenTheBoxHasNoHeight()
    {
        var prepared = Figure.Single(Plots.BoxPlot([90, 10, 10, -20, 10, 10, 90, 10, 10, 10, 10, 10, 10])).Prepare();
        var table = prepared.GetTable("layer-1");
        Assert.Equal([0, 3, 6], Assert.Single(table.OutlierRows));
        Assert.Equal([90, -20, 90], Assert.Single(table.Values<ImmutableArray<int>>("outliers")));
        Assert.Equal(["10"], table.ExactValues("lowerWhisker"));
        Assert.Equal(["10"], table.ExactValues("upperWhisker"));
        var points = SvgFile.Read(Layout(prepared).Picture).Points;
        Assert.Equal(3, points.Length);
        Assert.Equal(points[0], points[2]);
        Assert.True(points[0].Y < points[1].Y);
        Assert.Contains("3 outliers", prepared.Summary, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void AConstantSampleDrawsItsMedian(int count)
    {
        var prepared = Figure.Single(Plots.BoxPlot(Enumerable.Repeat(42, count).ToArray())).Prepare();
        Assert.False(prepared.IsEmpty);
        var table = prepared.GetTable("layer-1");
        Assert.Equal(["42"], table.ExactValues("median"));
        Assert.Empty(Assert.Single(table.OutlierRows));
        var drawing = SvgFile.Read(Layout(prepared).Picture);
        Assert.Empty(drawing.Points);
        var median = Assert.Single(drawing.Lines);
        Assert.Equal(median[0].Y, median[1].Y);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnInlierInsideTheBoxDoesNotDrawAnInwardWhisker(bool upper)
    {
        // The quartiles are 7.5 and 11.25. Zero is an outlier and the first inlier, 10, is inside the box.
        // Reflect the sample about 6 and reverse the axis to exercise the other end with the same geometry.
        int[] values = upper ? [0, 1, 2, 12] : [0, 10, 11, 12];
        var axis = Axis.Linear(new Range<int>(0, 12));
        var panel = Plots.BoxPlot(values).WithY(upper ? axis.Reverse() : axis);
        var prepared = Figure.Single(panel).Prepare();
        var table = prepared.GetTable("layer-1");
        var inside = upper ? 2 : 10;
        Assert.Equal(inside, Assert.Single(table.Values<double>(upper ? "upperWhisker" : "lowerWhisker")));
        Assert.Equal(upper ? 3 : 0, Assert.Single(Assert.Single(table.OutlierRows)));

        var layout = Layout(prepared);
        var drawing = SvgFile.Read(layout.Picture);
        var position = layout.Panels[0].Y!.ToPosition(inside);
        Assert.DoesNotContain(drawing.Lines.SelectMany(line => line), point => Math.Abs(point.Y - position) < 0.001);
        Assert.Equal(7, drawing.Lines.Length);
        Assert.Single(drawing.Points);
    }

    [Fact]
    public void GroupedArraysNameTheMissingArgument()
    {
        Assert.Throws<ArgumentNullException>("categories", () => Mark.BoxPlot((string[])null!, [1]));
        Assert.Throws<ArgumentNullException>("values", () => Plots.BoxPlot(["A"], (int[])null!));
    }

    [Fact]
    public void ARowNeedsBothInputsAndOmissionKeepsTheOriginalIndices()
    {
        var keys = Column.FromNullable<int>([4, null, 7, 4, null]);
        var values = Column.Copy<double>([1, 100, double.NaN, 3, double.NaN]);
        Assert.False(Figure.Single(Plots.BoxPlot(keys, values)).TryPrepare(out _, out var problems));
        Assert.Equal([1, 2, 4], problems.Select(fault => fault.Row));
        Assert.Equal(["x", "y", "x"], problems.Select(fault => fault.Channel));
        var prepared = Figure.Single(Plots.BoxPlot(keys, values, MissingValues.Omit)).Prepare();
        var table = prepared.GetTable("layer-1");
        Assert.Equal([1, 2, 4], table.OmittedRows);
        Assert.Equal([0, 3], Assert.Single(table.SourceRows));
        Assert.Equal([4], table.Values<int>("category"));
        Assert.Contains("Y from 1 to 3.", prepared.Summary, StringComparison.Ordinal);
        Assert.Contains("3 omitted", prepared.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void NoObservationsGiveAnEmptyTableAndNoInventedLimits()
    {
        var panel = Plots.BoxPlot(Column.Copy<double>([double.NaN]), MissingValues.Omit);
        var prepared = Figure.Single(panel).Prepare();
        Assert.True(prepared.IsEmpty);
        Assert.Contains("No usable rows.", prepared.Summary, StringComparison.Ordinal);
        Assert.Contains("Y has no limits.", prepared.Summary, StringComparison.Ordinal);
        var table = prepared.GetTable("layer-1");
        Assert.Equal([0], table.OmittedRows);
        Assert.Empty(table.ExactValues("median"));
        Assert.Empty(table.OutlierRows);
        Assert.Empty(table.SourceRows);
        Assert.True(Figure.Single(Plots.BoxPlot(Array.Empty<int>())).Prepare().IsEmpty);
    }

    [Fact]
    public void AGapInOneColumnDoesNotHideInfinityInTheOther()
    {
        var keys = Column.Copy<double>([double.NaN, double.PositiveInfinity]);
        var values = Column.Copy<double>([double.NegativeInfinity, double.NaN]);
        Assert.False(Figure.Single(Plots.BoxPlot(keys, values, MissingValues.Omit)).TryPrepare(out _, out var problems));
        Assert.Equal([0, 1], problems.Select(fault => fault.Row));
        Assert.Equal(["y", "x"], problems.Select(fault => fault.Channel));
    }

    [Fact]
    public void TheLegendShowsTheStrokeAndOnlyAddsAPointForOutliers()
    {
        var first = Mark.BoxPlot([1, 2, 3]).WithTitle("First");
        var second = Mark.BoxPlot([1, 2, 3, 4, 15]).WithTitle("Second").WithLineWidth(4);
        var prepared = Figure.Single(Panel.Create(first, second)).Prepare();
        var entries = LegendEntry.Group(prepared.Panels[0].Layers);
        Assert.All(entries, entry => Assert.True(entry.Lines));
        Assert.False(entries[0].Points);
        Assert.True(entries[1].Points);
        var layout = Layout(prepared);
        Assert.Equal(["First", "Second"], layout.Labels.Where(label => label.Role == LabelRole.Legend).Select(label => label.Text));
    }

    [Fact]
    public void InvalidObservationsAndAxesFailBeforeDrawing()
    {
        Assert.Throws<ArgumentException>(() => Mark.BoxPlot([1], [1, 2]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Mark.BoxPlot(Column.Copy([1]), (MissingValues)9));
        var invalid = Plots.BoxPlot(Column.Copy<double>([1, double.PositiveInfinity, 4]), MissingValues.Omit);
        Assert.False(Figure.Single(invalid).TryPrepare(out _, out var problems));
        Assert.Equal(1, Assert.Single(problems).Row);
        var nonpositive = Plots.BoxPlot([0, 2, 3]).WithY(Axis.Log10());
        Assert.False(Figure.Single(nonpositive).TryPrepare(out _, out problems));
        Assert.Equal(0, Assert.Single(problems).Row);
        Assert.False(Figure.Single(Plots.BoxPlot(["A"])).TryPrepare(out _, out problems));
        Assert.Equal(PlotDiagnosticCode.AxisTypeMismatch, Assert.Single(problems).Code);
        Assert.False(Figure.Single(Plots.BoxPlot([1, 2]).WithX(Axis.Linear())).TryPrepare(out _, out problems));
        Assert.Equal(PlotDiagnosticCode.AxisTypeMismatch, Assert.Single(problems).Code);
    }

    [Fact]
    public void ReversalPlacesTheMedianWhiskersAndOutlierAtTheirDataValues()
    {
        var panel = Plots.BoxPlot([1, 3, 5, 7, 9, 11, 13, 15, 30]).WithY(Axis.Linear(new Range<int>(0, 30)).Reverse());
        var layout = Layout(Figure.Single(panel).Prepare());
        var area = layout.Panels[0].PlotArea;
        var drawing = SvgFile.Read(layout.Picture);
        var lines = drawing.Lines;
        Assert.Equal(9, lines.Length);
        Check(lines[0], At(0.5, 1), At(0.5, 5));
        Check(lines[1], At(0.2, 5), At(0.2, 13));
        Check(lines[2], At(0.8, 5), At(0.8, 13));
        Check(lines[3], At(0.5, 13), At(0.5, 15));
        Check(lines[4], At(0.35, 1), At(0.65, 1));
        Check(lines[5], At(0.2, 5), At(0.8, 5));
        Check(lines[6], At(0.2, 9), At(0.8, 9));
        Check(lines[7], At(0.2, 13), At(0.8, 13));
        Check(lines[8], At(0.35, 15), At(0.65, 15));
        CheckPoint(Assert.Single(drawing.Points), At(0.5, 30));

        PointD At(double x, int value) => new(area.X + (area.Width * x), area.Y + (area.Height * value / 30));
    }

    [Fact]
    public void ClippingLeavesOpenEdgesAndDoesNotMoveCapsOrOutliersToTheLimits()
    {
        var panel = Plots.BoxPlot([1, 3, 5, 7, 9, 11, 13, 15, 30]).WithY(Axis.Linear(new Range<int>(3, 11)));
        var prepared = Figure.Single(panel).Prepare();
        Assert.Equal([8], Assert.Single(prepared.GetTable("layer-1").OutlierRows));
        var layout = Layout(prepared);
        var area = layout.Panels[0].PlotArea;
        var drawing = SvgFile.Read(layout.Picture);
        Assert.Empty(drawing.Points);
        Assert.Equal(5, drawing.Lines.Length);
        Check(drawing.Lines[0], At(0.5, 3), At(0.5, 5));
        Check(drawing.Lines[1], At(0.2, 5), At(0.2, 11));
        Check(drawing.Lines[2], At(0.8, 5), At(0.8, 11));
        Check(drawing.Lines[3], At(0.2, 5), At(0.8, 5));
        Check(drawing.Lines[4], At(0.2, 9), At(0.8, 9));

        PointD At(double x, int value) => new(area.X + (area.Width * x), area.Bottom - (area.Height * (value - 3) / 8));
    }

    private static PlotLayout Layout(PreparedFigure prepared)
    {
        var layout = FigureLayout.Create(prepared, new(1200, 800), new FixedTextMeasurer(), out var faults);
        Assert.Empty(faults);
        Assert.NotNull(layout);
        return layout;
    }

    private static void Check(PointD[] actual, PointD start, PointD end)
    {
        Assert.Equal(2, actual.Length);
        CheckPoint(actual[0], start);
        CheckPoint(actual[1], end);
    }

    private static void CheckPoint(PointD actual, PointD expected)
    {
        // The SVG writer rounds coordinates to three decimal places.
        Assert.Equal(expected.X, actual.X, 0.001);
        Assert.Equal(expected.Y, actual.Y, 0.001);
    }
}
