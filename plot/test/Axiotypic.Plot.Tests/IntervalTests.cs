// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

public class IntervalTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly SizeD _size = new(640, 480);
    private static readonly TextStyle _style = new(DejaVuSans.Regular, 12);

    [Fact]
    public void CountsRetainUnusedLevelsLabelsAndSourceRows()
    {
        var answers = new Series<int>([70, 40, 70]).WithName("stage")
            .WithCategories(CategorySet.CreateOrdered(40, 10, 70))
            .WithValueLabels([new(40, "Started"), new(10, "Practicing"), new(70, "Complete")]);
        var prepared = Figure.Single(Plots.Counts(answers)).Prepare(Token);
        var table = prepared.GetTable("layer-1");
        Assert.Equal([40, 10, 70], table.Values<int>("category"));
        Assert.Equal([1, 0, 2], table.Values<int>("count"));
        Assert.Empty(table.SourceRows[1]);
        Assert.Equal([0, 2], table.SourceRows[2]);
        var layout = prepared.Layout(_size, _style, CultureInfo.InvariantCulture, Token);
        Assert.Equal(["Started", "Practicing", "Complete"], layout.Labels.Where(l => l.Role == LabelRole.XTick).Select(l => l.Text));
    }

    [Fact]
    public void CountsRejectAnInfiniteCategoryEvenWhenNoRowUsesIt()
    {
        foreach (var observed in new[] { false, true })
        {
            double[] observations = observed ? [0, double.PositiveInfinity] : [0];
            var values = new Series<double>(observations)
                .WithCategories(CategorySet.CreateOrdered(0, double.PositiveInfinity));
            var figure = Figure.Single(Plots.Counts(values));

            Assert.False(figure.TryPrepare(out _, out var faults));
            var fault = Assert.Single(faults);
            Assert.Equal(PlotDiagnosticCode.InvalidData, fault.Code);
            Assert.Equal("layer-1", fault.Layer);
            Assert.Equal("x", fault.Channel);
            Assert.Equal(observed ? 1 : (int?)null, fault.Row);
        }
    }

    [Fact]
    public void DensitiesHaveUnitAreaAndOneFillAcrossUnequalWidths()
    {
        double[] edges = [0, 1, 4];
        var bins = Bins.Edges(edges);
        var layer = Mark.Histogram<int>([-1, 0, 1, 1, 2, 4, 5], bins, HistogramScale.Density);
        edges[1] = 2;
        var prepared = Figure.Single(Panel.Create(layer)).Prepare(Token);
        var table = prepared.GetTable("layer-1");
        Assert.Equal(["lower", "upper", "count", "density"], table.Names);
        Assert.Equal([1, 4], table.Values<int>("count"));
        Assert.Equal([0.0, 1.0], table.Values<double>("lower"));
        Assert.Equal([1.0, 4.0], table.Values<double>("upper"));
        Assert.Equal(["0.2", "4/15"], table.ExactValues("density"));
        Assert.Equal([0], table.UnderflowRows);
        Assert.Equal([6], table.OverflowRows);
        Assert.Equal([2, 3, 4, 5], table.SourceRows[1]);
        var heights = table.Values<double>("density");
        Assert.Equal(1, heights[0] + (3 * heights[1]), 1e-15);
        var svg = XDocument.Parse(SvgFile.Write(prepared.Layout(_size, _style, CultureInfo.InvariantCulture, Token).Picture));
        var fill = Assert.Single(svg.Root!.Elements(), e => e.Name.LocalName == "path" && e.Attribute("fill")?.Value == "#0072b2");
        Assert.Equal(2, fill.Attribute("d")!.Value.Count(c => c == 'M'));
    }

    [Fact]
    public void StatisticsRequireExplicitOmissionAndPreserveTheMissingRows()
    {
        var values = Column.FromNullable<double>([0, null, 2]);
        var bins = Bins.Edges<int>([0, 1, 2]);
        foreach (var policy in new[] { MissingValues.Reject, MissingValues.Omit })
        {
            foreach (var layer in new[] { Mark.Histogram(values, bins, HistogramScale.Count, policy), Mark.Counts(values, policy) })
            {
                var figure = Figure.Single(Panel.Create(layer));
                if (policy == MissingValues.Omit)
                {
                    var table = figure.Prepare(Token).GetTable("layer-1");
                    Assert.Equal([1], table.OmittedRows);
                    Assert.Equal([1, 1], table.Values<int>("count"));
                }
                else
                {
                    Assert.False(figure.TryPrepare(out _, out var diagnostics));
                    Assert.Equal(1, Assert.Single(diagnostics).Row);
                }
            }
        }
    }

    [Fact]
    public void OutsideRowsDoNotInventLimits()
    {
        var bins = Bins.Edges<int>([1, 2]);
        var prepared = Figure.Single(Panel.Create(Mark.Histogram<int>([0, 3], bins, HistogramScale.Density))).Prepare(Token);
        Assert.True(prepared.IsEmpty);
        Assert.Empty(prepared.GetTable("layer-1").SourceRows);
        var layout = prepared.Layout(_size, _style, CultureInfo.InvariantCulture, Token);
        Assert.Null(layout.Panels[0].X);
        Assert.Null(layout.Panels[0].Y);
    }

    [Fact]
    public void ReversingPreservesExactNeighborsAndTheDecimalMidpoint()
    {
        const long first = 1L << 53;
        const decimal end = 1.0000000000000001m;
        var axis = Axis.Linear().Reverse();
        var figure = Figure.Single(Plots.Line([first, first + 1], [1m, end]).WithX(axis).WithY(axis));
        var layout = figure.Prepare(Token).Layout(new(1200, 800), _style, CultureInfo.InvariantCulture, Token);
        var panel = layout.Panels[0];
        var x = panel.X!;
        var y = panel.Y!;
        Assert.True(x.ToPosition(first) > x.ToPosition(first + 1));
        Assert.Equal(first + 1, x.FromPosition<long>(x.ToPosition(first + 1)));
        Assert.Equal(first, x.FromPosition<long>(x.ToPosition(first)));
        Assert.Contains(layout.Labels, label => label.Text.StartsWith("9007199254740992", StringComparison.Ordinal));
        Assert.Contains(layout.Labels, label => label.Text.StartsWith("9007199254740993", StringComparison.Ordinal));
        Assert.True(y.ToPosition(1m) < y.ToPosition(end));
        Assert.Equal(1.00000000000000005m, y.FromPosition<decimal>((y.ToPosition(1m) + y.ToPosition(end)) / 2));
    }

    [Fact]
    public void AdjacentIntegerEdgesDoNotMergeWhenDoublesWould()
    {
        const long start = 1L << 53;
        long[] edges = [start, start + 1, start + 2];
        var layer = Mark.Histogram(edges, Bins.Edges(edges), HistogramScale.Count);
        var prepared = Figure.Single(Panel.Create(layer)).Prepare(Token);
        Assert.Equal([1, 2], prepared.GetTable("layer-1").Values<int>("count"));
        Assert.Equal([start, start + 1], prepared.GetTable("layer-1").Values<long>("lower"));
        Assert.Empty(prepared.Layout(_size, _style, CultureInfo.InvariantCulture, Token).Diagnostics);
    }

    [Fact]
    public void AReversedScaleMapsInteriorPositionsBackWithinTheStatedTolerance()
    {
        var panel = Plots.Line([-3.0, 7], [double.Epsilon, 3 * double.Epsilon]).WithX(Axis.Linear().Reverse());
        var place = Figure.Single(panel).Prepare(Token).Layout(_size, _style, CultureInfo.InvariantCulture, Token).Panels[0];
        for (var i = 0; i <= 100; i++)
        {
            var value = (i / 10.0) - 3;
            Assert.Equal(value, place.X!.FromPosition<double>(place.X.ToPosition(value)), 1e-11);
        }

        Assert.Equal(2 * double.Epsilon, place.Y!.FromPosition<double>(place.Y.ToPosition(2 * double.Epsilon)));
        Assert.Throws<ArgumentOutOfRangeException>(() => place.X!.FromPosition<double>(double.NaN));
    }

    [Fact]
    public void ABarThatRoundsToItsBaselineReportsTheLostHeight()
    {
        var tiny = Plots.Bars(["A"], [double.Epsilon]);
        var axis = Axis.Linear(new Range<double>(0, 1));
        var prepared = Figure.Single(tiny.WithY(axis)).Prepare(Token);
        var layout = prepared.Layout(_size, _style, CultureInfo.InvariantCulture, Token);
        var warning = Assert.Single(layout.Diagnostics);
        Assert.Equal(PlotDiagnosticCode.PrecisionLoss, warning.Code);
        Assert.Equal("y", warning.Channel);
        Assert.Equal(0, warning.Row);

        var zero = Figure.Single(Plots.Bars(["A"], [0]).WithY(axis)).Prepare(Token);
        Assert.Empty(zero.Layout(_size, _style, CultureInfo.InvariantCulture, Token).Diagnostics);
        var clipped = Figure.Single(tiny.WithY(Axis.Linear(new Range<double>(0.1, 1)))).Prepare(Token);
        Assert.Empty(clipped.Layout(_size, _style, CultureInfo.InvariantCulture, Token).Diagnostics);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EachBoxAndRuleIsWhereItsCoordinatesPutIt(bool reverse)
    {
        // Each box is given as shares of the plot area, from the left and from the top. A box stops at the limits.
        Check(
            Panel.Create(Mark.Rectangles([2, -5, 9, 20], [4, 1, 30, 25], [1, 0, 3, 0], [3, 4, 9, 1]))
                .WithX(Numeric(0, 10)).WithY(Axis.Linear(new Range<int>(0, 4))),
            [(0.2, 0.25, 0.4, 0.75), (0, 0, 0.1, 1), (0.9, 0, 1, 0.25)]);

        // The second of three bins has the density 2 / 4 / 2, and the axis stops at 0.5. The first bin has no height.
        // A line at each inner edge follows the boxes.
        Check(
            Panel.Create(Mark.Histogram([1, 2, 3, 4], Bins.Edges([-1, 1, 3, 5]), HistogramScale.Density))
                .WithX(Numeric(-1, 5)).WithY(Axis.Linear(new Range<double>(0, 0.5))),
            [(1 / 3.0, 0.5, 2 / 3.0, 1), (2 / 3.0, 0.5, 1, 1), (1 / 3.0, 0.5, 1 / 3.0, 1), (2 / 3.0, 0.5, 2 / 3.0, 1)]);

        // A bar fills four fifths of its half of the axis, and starts from zero.
        var categories = reverse ? Axis.Category().Reverse() : Axis.Category();
        Check(
            Panel.Create(Mark.Bars(["a", "b"], [3, -1])).WithX(categories).WithY(Axis.Linear(new Range<int>(-1, 3))),
            [(0.05, 0, 0.45, 0.75), (0.55, 0.75, 0.95, 1)]);

        // The rules cross the whole area, and one beyond the limits is not drawn.
        Check(
            Panel.Create(Mark.RuleX(3), Mark.RuleY(1), Mark.RuleX(11)).WithX(Numeric(0, 10)).WithY(Axis.Linear(new Range<int>(0, 4))),
            [(0.3, 0, 0.3, 1), (0, 0.75, 1, 0.75)]);

        Axis Numeric(int start, int end)
        {
            var axis = Axis.Linear(new Range<int>(start, end));
            return reverse ? axis.Reverse() : axis;
        }

        void Check(Panel panel, (double Left, double Top, double Right, double Bottom)[] expected)
        {
            var layout = FixedTextLayout.Create(Figure.Single(panel).Prepare());
            var area = layout.Panels[0].PlotArea;
            // The page and the axes come first.
            var paths = XDocument.Parse(SvgFile.Write(layout.Picture)).Root!.Elements().Where(e => e.Name.LocalName == "path").Skip(2);
            var parts = paths.SelectMany(path => path.Attribute("d")!.Value.Split('M', StringSplitOptions.RemoveEmptyEntries));
            var boxes = parts.Select(part => SvgFile.ReadPart(part.TrimEnd('Z'))).Select(corners => new[]
            {
                corners.Min(corner => corner.X), corners.Min(corner => corner.Y),
                corners.Max(corner => corner.X), corners.Max(corner => corner.Y),
            }).ToArray();

            Assert.Equal(expected.Length, boxes.Length);
            Assert.All(expected.Zip(boxes), pair =>
            {
                var (left, top, right, bottom) = pair.First;
                (left, right) = reverse ? (1 - right, 1 - left) : (left, right);
                double[] corners =
                [
                    area.X + (left * area.Width), area.Y + (top * area.Height),
                    area.X + (right * area.Width), area.Y + (bottom * area.Height),
                ];

                // The file has three decimals.
                Assert.All(corners.Zip(pair.Second), item => Assert.Equal(item.First, item.Second, 0.001));
            });
        }
    }

    [Fact]
    public void CategoriesCannotBeTheHeightsOfBars()
    {
        var stages = new Series<int>([40, 70]).WithCategories(CategorySet.CreateOrdered(40, 70));
        var categoricalHeights = Mark.Bars(Column.Copy(["A", "B"]), Column.FromSeries(stages));
        var categoricalAxis = Plots.Bars(["A", "B"], [40, 70]).WithY(Axis.Category());
        foreach (var panel in new[] { Panel.Create(categoricalHeights), categoricalAxis })
        {
            Assert.False(Figure.Single(panel).TryPrepare(out _, out var faults));
            var fault = Assert.Single(faults);
            Assert.Equal(PlotDiagnosticCode.AxisTypeMismatch, fault.Code);
            Assert.Equal("y", fault.Channel);
        }
    }

    [Fact]
    public void ALayerWithNoCompleteRowsDoesNotSetTheSharedCategoryOrder()
    {
        var empty = Mark.Bars(Column.Copy(["A"]), Column.FromNullable<int>([null]));
        var observed = Mark.Bars(["B", "C"], [1, 2]);
        foreach (var panel in new[] { Panel.Create(empty, observed), Panel.Create(observed, empty) })
        {
            var layout = Figure.Single(panel).Prepare(Token).Layout(_size, _style, CultureInfo.InvariantCulture, Token);
            Assert.Equal(["B", "C"], layout.Labels.Where(l => l.Role == LabelRole.XTick).Select(l => l.Text));
        }
    }

    [Fact]
    public void ARepeatedBarIsAnErrorUnlessOneHeightIsMissing()
    {
        var categories = Column.Copy(["A", "A"]);
        var invalid = Mark.Bars(categories, Column.Copy([1, 2]));
        Assert.False(Figure.Single(Panel.Create(invalid)).TryPrepare(out _, out var faults));
        Assert.Equal(1, Assert.Single(faults).Row);

        var bars = Mark.Bars(categories, Column.FromNullable<int>([1, null]));
        var prepared = Figure.Single(Panel.Create(bars)).Prepare(Token);
        Assert.Equal(new RowRun(0, 1), Assert.Single(prepared.Panels[0].Layers[0].Runs));
    }

    [Fact]
    public void AnExplicitSeriesUsesOneLegendEntryAndTheThemeLeavesGeometryAlone()
    {
        var panel = Panel.Create(
            Mark.Bars(["a", "b"], [2, 3]).WithTitle("Observed"),
            Mark.Points(Column.Copy(["a", "b"]), Column.Copy([2, 3])).WithTitle("Observed")).WithX(Axis.Category());
        var figure = Figure.Single(panel).WithDescription("Two observations");
        var light = figure.Prepare(Token).Layout(_size, _style, CultureInfo.InvariantCulture, Token);
        var dark = figure.WithTheme(PlotTheme.Dark).Prepare(Token).Layout(_size, _style, CultureInfo.InvariantCulture, Token);
        Assert.Equal(light.Panels[0].PlotArea, dark.Panels[0].PlotArea);
        Assert.Equal<PlacedLabel>(light.Labels, dark.Labels);
        Assert.Equal("Observed", Assert.Single(light.Labels, label => label.Role == LabelRole.Legend).Text);
        Assert.NotEqual(SvgFile.Write(light.Picture), SvgFile.Write(dark.Picture));
        var page = XDocument.Parse(SvgFile.Write(dark.Picture));
        var markers = page.Root!.Elements().Where(e => e.Name.LocalName == "g" && e.Attribute("stroke")?.Value == "#1a1f28");
        // Two observations and the sample in the shared legend have a contrasting outline.
        Assert.Equal(3, markers.SelectMany(group => group.Elements()).Count());
        using var stream = new MemoryStream();
        figure.WriteSvg(stream);
        stream.Position = 0;
        var root = XDocument.Load(stream).Root!;
        // Drawing appends the original text of the outlined labels after the supplied description.
        Assert.StartsWith("Two observations\na\nb\n", root.Element(root.Name.Namespace + "desc")!.Value, StringComparison.Ordinal);
        Assert.Equal("Plot", root.Element(root.Name.Namespace + "title")!.Value);
    }
}
