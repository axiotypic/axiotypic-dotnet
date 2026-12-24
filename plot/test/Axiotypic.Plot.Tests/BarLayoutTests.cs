// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using Axiotypic.Drawing;
using Axiotypic.Numerics;

namespace Axiotypic.Plot.Tests;

public class BarLayoutTests
{
    private const double Tolerance = 1e-11;

    private static readonly FixedTextMeasurer _text = new();

    [Fact]
    public void TheStagePageMatchesItsExpectedFile()
    {
        // The plot area is 300 by 200 and starts at (49, 27). On the left are a margin of 8, a title of 14, three characters of 6 and
        // 9 for a tick and its gap. Above are the margin, a title and half a label, 8 + 14 + 5. Each band is 100 wide, so the
        // bars start 10 into it and are 80 wide. A count of 1 is 100 high. The empty category has no contour.
        const string expected = """
            <?xml version="1.0" encoding="utf-8"?>
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="357" height="254" viewBox="0 0 357 254">
              <path d="M0 0L357 0L357 254L0 254Z" fill="#ffffff" />
              <path d="M49 27L49 227L349 227M99 227L99 232M199 227L199 232M299 227L299 232M49 227L44 227M49 177L44 177M49 127L44 127M49 77L44 77M49 27L44 27" fill="none" stroke="#000000" stroke-width="1" />
              <path d="M59 227L59 127L139 127L139 227ZM259 227L259 27L339 27L339 227Z" fill="#0072b2" />
            </svg>

            """;

        var layout = Layout(Stages(), new(357, 254));

        Assert.Equal(expected.ReplaceLineEndings("\n"), SvgFile.Write(layout.Picture));
        Assert.Equal(["Started", "Practicing", "Complete"], Labels(layout, LabelRole.XTick).Select(label => label.Text));
        Assert.Equal([99.0, 199, 299], Labels(layout, LabelRole.XTick).Select(label => label.Box.X + (label.Box.Width / 2)));
    }

    [Fact]
    public void AHistogramOfOneColorIsOnePath()
    {
        // The plot area is 300 by 200 and starts at (23, 13). On the left are the margin, one digit and a tick with its gap, 8 + 6 + 9. On
        // the right are half a digit and the margin, 3 + 8. The edge 1 is a quarter of the way across, at 98. Counts of 1 and 4 are 50
        // and 200 high. The two bars share the edge between them.
        var layout = Layout(Histogram(HistogramScale.Count), new(334, 240));

        Assert.Equal(new(23, 13, 300, 200), Round(layout.Panels[0].PlotArea));
        var path = Assert.Single(Shapes(layout));
        Assert.Equal("M23 213L23 163L98 163L98 213ZM98 213L98 13L323 13L323 213Z", path);
    }

    [Fact]
    public void TheFilesDoNotDependOnTheCulture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            // This culture writes a decimal comma and another minus sign.
            CultureInfo.CurrentCulture = new CultureInfo("sv-SE");
            TheStagePageMatchesItsExpectedFile();
            AHistogramOfOneColorIsOnePath();
            var bars = Figure.Single(Plot.Bars([-1.5, 2.5], [-1.5, 2.5])).Prepare();
            Assert.Equal(["-1.5", "2.5"], bars.Panels[0].X.Categories!.Texts);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void NeighborsMeetInOneNumber()
    {
        // A thousand widths that no double holds, on a page where a bar is not a whole number of thousandths wide. The right side of each bar must have the same digits as the left of the next.
        var edges = Enumerable.Range(0, 1001).Select(i => i / 7.0).ToArray();
        var values = edges[..^1];
        var layout = Layout(
            Figure.Single(Panel.Create(Mark.Histogram(values, Bins.Edges(edges), HistogramScale.Density))), new(977.1237, 333));

        var bars = Assert.Single(Shapes(layout)).Split('M', StringSplitOptions.RemoveEmptyEntries)
            .Select(bar => bar.TrimEnd('Z').Split('L').Select(point => point.Split(' ')[0]).ToArray()).ToArray();
        Assert.Equal(1000, bars.Length);
        Assert.All(bars.Zip(bars.Skip(1)), pair => Assert.Equal(pair.First[2], pair.Second[0]));
    }

    [Fact]
    public void ANegativeBarHangsFromZero()
    {
        // The label "-1" makes the plot area start at 8 + 12 + 9. It is 300 wide, so there are two bands of 150 with bars of 120. The
        // limits are -1 and 3, so zero is a quarter of the way up from 213 to 13, at 163.
        var layout = Layout(Figure.Single(Plot.Bars(["a", "b"], [-1, 3])), new(337, 240));

        Assert.Equal(new(29, 13, 300, 200), Round(layout.Panels[0].PlotArea));
        Assert.Equal(
            "M44 213L44 163L164 163L164 213ZM194 163L194 13L314 13L314 163Z", Assert.Single(Shapes(layout)));
    }

    [Fact]
    public void BarsAreCutAtTheLimits()
    {
        // The first bar is below the limits, the second fills them, and the third ends halfway.
        var panel = Plot.Bars(["a", "b", "c"], [1.0, double.MaxValue, 3]).WithY(Axis.Linear(new Range<int>(2, 4)));
        var layout = Layout(Figure.Single(panel), new(640, 480));
        var area = layout.Panels[0].PlotArea;

        var tops = Assert.Single(Shapes(layout)).Split('M', StringSplitOptions.RemoveEmptyEntries)
            .Select(bar => bar.Split('L').Take(2).Select(point => double.Parse(point.Split(' ')[1], CultureInfo.InvariantCulture)).ToArray()).ToArray();
        Assert.Equal([[area.Bottom, area.Y], [area.Bottom, area.Y + (area.Height / 2)]], tops, (a, b) => Math.Abs(a[0] - b[0]) < 0.001 && Math.Abs(a[1] - b[1]) < 0.001);

        // The page rounds a position to 0.001 units.
        var wide = Panel.Create(Mark.Histogram([1, 2, 3], Bins.Edges([-1e300, 2, 1e300]), HistogramScale.Count)).WithX(Axis.Linear(new Range<int>(0, 4)));
        var cut = Layout(Figure.Single(wide), new(640, 480));
        var numbers = Assert.Single(Shapes(cut)).Split('M', StringSplitOptions.RemoveEmptyEntries)
            .Select(bar => double.Parse(bar.Split(' ')[0], CultureInfo.InvariantCulture)).ToArray();
        Assert.Equal(cut.Panels[0].PlotArea.X, numbers[0], 0.001);
        Assert.Equal(cut.Panels[0].PlotArea.X + (cut.Panels[0].PlotArea.Width / 2), numbers[1], 0.001);
    }

    [Fact]
    public void ARuleCrossesThePlotArea()
    {
        var panel = Plot.Points([0, 4], [0, 4]).Add(Mark.RuleX(1)).Add(Mark.RuleY(2)).Add(Mark.RuleY(9)).WithY(Axis.Linear(new Range<int>(0, 4)));
        var layout = Layout(Figure.Single(panel), new(640, 480));
        var area = layout.Panels[0].PlotArea;

        // The last rule is outside the limits.
        var lines = SvgFile.Read(layout.Picture).Lines;
        Assert.Equal(2, lines.Length);
        AssertLine(lines[0], new(area.X + (area.Width / 4), area.Bottom), new(area.X + (area.Width / 4), area.Y));
        AssertLine(lines[1], new(area.X, area.Y + (area.Height / 2)), new(area.Right, area.Y + (area.Height / 2)));

        // A rule needs no other layer, and no other axis.
        Assert.Single(SvgFile.Read(Layout(Figure.Single(Panel.Create(Mark.RuleY(5))), new(640, 480)).Picture).Lines);

        static void AssertLine(PointD[] line, PointD start, PointD end)
        {
            Assert.Equal([start.X, start.Y, end.X, end.Y], line.SelectMany(point => new[] { point.X, point.Y }), (a, b) => Math.Abs(a - b) < 0.001);
        }
    }

    [Fact]
    public void ACategoryHasAPosition()
    {
        var place = Layout(Stages(), new(357, 254)).Panels[0];

        Assert.Null(place.X);
        Assert.NotNull(place.Y);
        Assert.Null(place.YCategories);
        Assert.Equal(99, place.XCategories!.ToPosition(40), Tolerance);
        Assert.Equal(199, place.XCategories.ToPosition(10), Tolerance);
        Assert.Equal(299, place.XCategories.ToPosition(70), Tolerance);
        Assert.Throws<ArgumentException>("category", () => place.XCategories.ToPosition(0));
        Assert.Throws<ArgumentException>("category", () => place.XCategories.ToPosition(40L));

        // On the vertical axis, the first category is at the bottom.
        var names = Panel.Create(Mark.Points(Column.Copy([1, 2]), Column.Copy(["a", "b"]))).WithY(Axis.Category());
        var up = Layout(Figure.Single(names), new(357, 254)).Panels[0];
        Assert.Null(up.Y);
        Assert.Equal(up.PlotArea.Y + (up.PlotArea.Height * 0.75), up.YCategories!.ToPosition("a"), Tolerance);
        Assert.Throws<ArgumentNullException>("category", () => up.YCategories.ToPosition<string>(null!));

        // Points sit in the middle of their bands.
        Assert.Equal(
            [up.PlotArea.Y + (up.PlotArea.Height * 0.75), up.PlotArea.Y + (up.PlotArea.Height * 0.25)],
            SvgFile.Read(Layout(Figure.Single(names), new(357, 254)).Picture).Points.Select(point => point.Y),
            (a, b) => Math.Abs(a - b) < 0.001);
    }

    [Fact]
    public void NoLabelIsLeftOut()
    {
        // "Practicing" and "Complete" are 60 and 48 long. Their centers must be 54 + 5 apart, so three bands take 177. On the left
        // are the margin, a title, one digit and a tick with its gap, 8 + 14 + 6 + 9, because "0" and "2" need less room than "0.5". On
        // the right is the margin of 8.
        Assert.NotNull(FigureLayout.Create(Stages().Prepare(), new(222, 254), _text, out _));
        Assert.Null(FigureLayout.Create(Stages().Prepare(), new(221, 254), _text, out var faults));

        var fault = Assert.Single(faults);
        Assert.Equal((PlotDiagnosticCode.NotEnoughSpace, "x"), (fault.Code, fault.Channel));
        Assert.StartsWith("The x axis of panel 'panel-1' needs 177 units of width to show 3 tick labels", fault.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ALongFirstCategoryTakesOnlyTheRoomThatItNeeds()
    {
        // The label is 81 to each side of a tick that is far more than that from the edge of the page.
        var expected = Layout(Named("a", "b", "c"), new(1000, 480)).Panels[0].PlotArea;
        Assert.Equal(expected, Layout(Named("A category with a long name", "b", "c"), new(1000, 480)).Panels[0].PlotArea);

        // Here half of the label is 120, and it must start at 8. With two bands the tick is a quarter of the way along, so an axis of
        // length n starts at 128 - n / 4. It ends at 392, so n is 352 and the start is 40.
        var layout = Layout(Named(new string('m', 40), "b"), new(400, 480));
        Assert.Equal((40, 352), (Math.Round(layout.Panels[0].PlotArea.X, 9), Math.Round(layout.Panels[0].PlotArea.Width, 9)));
        Assert.Equal(8, Labels(layout, LabelRole.XTick).First().Box.X, Tolerance);
    }

    [Fact]
    public void ALongFirstLabelUsesTheRoomOfItsBand()
    {
        // Each label is 108 long and needs 5 more beside the next, so three bands take 339. The margins take 8 + 6 + 9 and 8. The first
        // label starts 2.5 into its band, so it does not need a wider margin.
        var name = new string('n', 17);
        var bars = Figure.Single(Plot.Bars([$"{name}1", $"{name}2", $"{name}3"], [1, 2, 4])).Prepare();

        var layout = FigureLayout.Create(bars, new(370, 240), _text, out var faults);

        Assert.Empty(faults.Select(fault => fault.Message));
        Assert.Equal(new(23, 13, 339, 200), Round(layout!.Panels[0].PlotArea));
        Assert.Equal([25.5, 138.5, 251.5], Labels(layout, LabelRole.XTick).Select(label => Math.Round(label.Box.X, 9)));
        Assert.Null(FigureLayout.Create(bars, new(369, 240), _text, out _));
    }

    [Fact]
    public void OneCategoryNeedsRoomForItsLabel()
    {
        // The label is 60 long, and a margin of 8 is on each side.
        Assert.Equal(8, Labels(Layout(Named("Practicing"), new(76, 480)), LabelRole.XTick).Single().Box.X, Tolerance);
        Assert.Null(FigureLayout.Create(Named("Practicing").Prepare(), new(75, 480), _text, out var faults));
        Assert.StartsWith(
            "The x axis of panel 'panel-1' needs 60 units of width to show 1 tick label, but the page of 75 by 480 leaves 59.",
            Assert.Single(faults).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void OneCategoryOnTheVerticalAxisNeedsOneLine()
    {
        // The row has no x, so the other axis has no labels. A line is 10 high, and a margin of 8 is above and below it.
        var figure = Figure.Single(Panel.Create(Mark.Points(Column.Copy([double.NaN]), Column.Copy(["a"]))).WithY(Axis.Category()));

        Assert.Equal(8, Labels(Layout(figure, new(400, 26)), LabelRole.YTick).Single().Box.Y, Tolerance);
        Assert.Null(FigureLayout.Create(figure.Prepare(), new(400, 25.5), _text, out var faults));
        Assert.StartsWith(
            "The y axis of panel 'panel-1' needs 10 units of height to show 1 tick label, but the page of 400 by 25.5 leaves 9.",
            Assert.Single(faults).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void TheTallestBarEndsExactlyAtTheTopOfThePlotArea()
    {
        var prepared = Named("a", "b", "c").Prepare();
        for (var height = 100.0; height < 1100; height += 1.37)
        {
            var place = FigureLayout.Create(prepared, new(640, height), _text, out _)!.Panels[0];
            Assert.Equal(place.PlotArea.Y, place.Y!.ToPosition(3));
            Assert.Equal(place.PlotArea.Bottom, place.Y.ToPosition(0));
        }
    }

    [Fact]
    public void TheLongestAxisIsTheOneThatEveryPairOfLabelsAllows()
    {
        var random = new Philox(6);
        for (var round = 0; round < 5000; round++)
        {
            var count = 1 + (int)(random.NextDouble() * 12);
            var labels = Enumerable.Range(0, count)
                .Select(i => (Share: ((2.0 * i) + 1) / (2 * count), Half: random.NextDouble() * random.NextDouble() * 150)).ToArray();
            var start = 8 + (random.NextDouble() * 50);
            var after = random.NextDouble() * 9;

            // This is the length by its definition. No label here is too long for the 392 units on its own.
            var expected = 400 - after - start;
            foreach (var low in labels.Append((Share: 0, Half: start - 8)))
            {
                expected = labels.Append((Share: 1, Half: after)).Where(high => high.Share > low.Share)
                    .Select(high => (392 - low.Half - high.Half) / (high.Share - low.Share)).Append(expected).Min();
            }

            var (from, length) = FigureLayout.Stretch(labels, 8, start, 400, after);

            Assert.Equal(expected, length, 1e-9);
            Assert.All(labels, label => Assert.InRange(from + (label.Share * length), 8 + label.Half - 1e-9, 400 - label.Half + 1e-9));
        }
    }

    [Fact]
    public void NothingToDrawGivesNoShape()
    {
        Assert.Empty(Shapes(Layout(Figure.Single(Plot.Bars(["a"], [0])), new(357, 254))));
        Assert.Empty(Shapes(Layout(Figure.Single(Panel.Create(Mark.Histogram([9.0], Bins.Edges([0, 1]), HistogramScale.Density))), new(357, 254))));
        Assert.Null(Layout(Figure.Single(Panel.Create(Mark.Counts(Column.Copy(Array.Empty<int>())))), new(357, 254)).Panels[0].XCategories);
    }

    /// <summary>Bars with heights of 1, 3 and 2.</summary>
    private static Figure Named(params string[] names)
    {
        int[] heights = [1, 3, 2];
        return Figure.Single(Plot.Bars(names, heights[..names.Length]));
    }

    private static Figure Stages()
    {
        var stages = Series.Create([70, 40, 70], "stage", CategorySet.CreateOrdered(40, 10, 70))
            .WithValueLabels([new(40, "Started"), new(10, "Practicing"), new(70, "Complete")]);
        return Figure.Single(Plot.Counts(stages).WithY(Axis.Linear().WithTitle("Responses"))).WithTitle("Responses by stage");
    }

    private static Figure Histogram(HistogramScale scale)
    {
        return Figure.Single(Panel.Create(Mark.Histogram([0.0, 1, 1, 2, 4], Bins.Edges([0, 1, 4]), scale)));
    }

    private static PlotLayout Layout(Figure figure, SizeD size)
    {
        var layout = FigureLayout.Create(figure.Prepare(), size, _text, out var faults);
        Assert.Empty(faults.Select(fault => fault.Message));
        return layout!;
    }

    private static IEnumerable<PlacedLabel> Labels(PlotLayout layout, LabelRole role)
    {
        return layout.Labels.Where(label => label.Role == role);
    }

    /// <summary>Returns the data of each filled path after the page.</summary>
    private static string[] Shapes(PlotLayout layout)
    {
        return [.. XDocument.Parse(SvgFile.Write(layout.Picture)).Root!.Elements().Skip(2)
            .Where(element => element.Name.LocalName == "path" && element.Attribute("fill")!.Value != "none")
            .Select(element => element.Attribute("d")!.Value)];
    }

    private static RectD Round(RectD area)
    {
        return new(Math.Round(area.X, 9), Math.Round(area.Y, 9), Math.Round(area.Width, 9), Math.Round(area.Height, 9));
    }
}
