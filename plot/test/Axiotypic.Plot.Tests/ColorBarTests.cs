// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;
using Axiotypic.Plot.Raster;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

/// <summary>Reads the colors of points and of the bar from the pixels, and checks the place of the bar.</summary>
/// <remarks>The positions come from the axes and the tick labels of the layout, as a reader would find them.</remarks>
public class ColorBarTests
{
    private const int PixelsPerUnit = 2;

    private static readonly FixedTextMeasurer _text = new();
    private static readonly SizeD _page = new(600, 400);
    private static readonly Rgba32 _firstSeries = new(0, 114, 178, 255);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PanelsWithOneScaleGiveOneNumberOneColor(bool exchanged)
    {
        var wide = Panel.Create(Points([0, 1, 2], [0, 1, 2]).WithColorValues([-10, 0, 10]));
        var narrow = Panel.Create(Points([0, 1], [0, 1]).WithColorValues([0, 10]));
        var layout = Layout((exchanged ? Figure.Grid(1, 2, narrow, wide) : Figure.Grid(1, 2, wide, narrow)).WithSharedColorScale());
        using var page = Render(layout);
        var (first, second) = exchanged ? (layout.Panels[1], layout.Panels[0]) : (layout.Panels[0], layout.Panels[1]);

        var (low, zero, ten) = (page.At(Place(first, 0, 0)), page.At(Place(first, 1, 1)), page.At(Place(first, 2, 2)));
        Assert.Equal((zero, ten), (page.At(Place(second, 0, 0)), page.At(Place(second, 1, 1))));
        Assert.Equal(3, new[] { low, zero, ten }.Distinct().Count());

        // There is one bar, and it shows the same colors beside the same numbers.
        Assert.Equal((-10, 10), Ends(layout));
        AssertClose(low, page.At(OnBar(layout, -10, -2)));
        AssertClose(zero, page.At(OnBar(layout, 0)));
        AssertClose(ten, page.At(OnBar(layout, 10, 2)));
    }

    [Fact]
    public void WithoutSharingThePanelsHaveTheirOwnColors()
    {
        // This shows that the test above can fail.
        var wide = Panel.Create(Points([0, 1, 2], [0, 1, 2]).WithColorValues([-10, 0, 10]));
        var narrow = Panel.Create(Points([0, 1], [0, 1]).WithColorValues([0, 10]));
        var layout = Layout(Figure.Grid(1, 2, wide, narrow));
        using var page = Render(layout);

        Assert.NotEqual(page.At(Place(layout.Panels[0], 1, 1)), page.At(Place(layout.Panels[1], 0, 0)));
        Assert.Equal(2, layout.Labels.Count(label => label.Role == LabelRole.ColorTick && Number(label) == 10));
    }

    [Fact]
    public void AnUnevenRangePutsGrayAtItsMiddle()
    {
        var panel = Panel.Create(Points([0, 1, 2, 3], [0, 1, 2, 3]).WithColorValues([-5, 0, 5, 10])).WithColorScale(ColorScale.Around(0));
        var layout = Layout(Figure.Single(panel));
        using var page = Render(layout);
        var place = layout.Panels[0];

        var gray = page.At(Place(place, 1, 1));
        Assert.True(gray.R == gray.G && gray.G == gray.B, $"The middle has the color {gray}.");
        AssertClose(gray, page.At(OnBar(layout, 0)));
        AssertClose(page.At(Place(place, 0, 0)), page.At(OnBar(layout, -5, -2)));
        AssertClose(page.At(Place(place, 2, 2)), page.At(OnBar(layout, 5)));
        AssertClose(page.At(Place(place, 3, 3)), page.At(OnBar(layout, 10, 2)));

        // Zero is a third of the way up, not halfway.
        var (bottom, zero, top) = (Middle(layout, -5), Middle(layout, 0), Middle(layout, 10));
        Assert.Equal(1.0 / 3, (bottom - zero) / (bottom - top), 1e-9);
    }

    [Fact]
    public void AConstantHasOneColorThatTheBarShows()
    {
        var layout = Layout(Figure.Single(Panel.Create(Points([0, 1], [0, 1]).WithColorValues([10, 10]))));
        using var page = Render(layout);

        var color = page.At(Place(layout.Panels[0], 0, 0));
        Assert.Equal(color, page.At(Place(layout.Panels[0], 1, 1)));
        AssertClose(color, page.At(OnBar(layout, 10)));
    }

    [Theory]
    [InlineData(PlotTheme.Light)]
    [InlineData(PlotTheme.Dark)]
    public void AMissingNumberLooksLikeNoNumber(PlotTheme theme)
    {
        double?[] values = [-10, 0, null, 10];
        var panel = Panel.Create(Points([0, 1, 2, 3], [0, 1, 2, 3]).WithColorValues(Column.FromNullable(values)).WithMarkerSize(12))
            .WithColorScale(ColorScale.Around(0).WithMissingLabel("No reading"));
        var layout = Layout(Figure.Single(panel).WithTheme(theme));
        using var page = Render(layout);
        var place = layout.Panels[0];
        var background = page.At(new(1, 1));

        Assert.Equal(background, page.At(Place(place, 2, 2)));
        Assert.NotEqual(background, page.At(Place(place, 1, 1)));

        // It has an outline. So has the sample in the key, which is below the bar.
        var center = Place(place, 2, 2);
        Assert.Contains(Enumerable.Range(0, 40), step => page.At(new(center.X + (step / 4.0), center.Y)) != background);
        var label = Assert.Single(layout.Labels, label => label.Role == LabelRole.ColorMissing);
        Assert.Equal("No reading", label.Text);
        Assert.True(label.Box.Y > Middle(layout, -10));
        var sample = new PointD(label.Box.X - 4 - 7, label.Box.Y + 5);
        Assert.Equal(background, page.At(sample));
        Assert.Contains(Enumerable.Range(0, 28), step => page.At(new(sample.X + (step / 4.0), sample.Y)) != background);
    }

    [Fact]
    public void WithoutAnyNumberThereIsAKeyAndNoBar()
    {
        double?[] values = [null, null];
        var layout = Layout(Figure.Single(Panel.Create(Points([0, 1], [0, 1]).WithColorValues(Column.FromNullable(values)))));
        using var page = Render(layout);

        Assert.Empty(Texts(layout, LabelRole.ColorTick));
        Assert.Equal(["Missing"], Texts(layout, LabelRole.ColorMissing));
        Assert.Equal(Colors.White, page.At(Place(layout.Panels[0], 0, 0)));
    }

    [Fact]
    public void FixedLimitsKeepTheBarWhenEveryNumberIsMissing()
    {
        double?[] values = [null, null];
        var panel = Panel.Create(Points([0, 1], [0, 1]).WithColorValues(Column.FromNullable(values)))
            .WithColorScale(ColorScale.LowToHigh(new Range<int>(0, 10)));
        var layout = Layout(Figure.Single(panel));
        using var page = Render(layout);

        Assert.Equal((0, 10), Ends(layout));
        Assert.Equal(["Missing"], Texts(layout, LabelRole.ColorMissing));
        Assert.Equal(Colors.White, page.At(Place(layout.Panels[0], 0, 0)));
    }

    [Fact]
    public void APointWithoutAPositionTakesNoRoomForABar()
    {
        // Nothing has a color, so there is neither a bar nor a key.
        var line = Mark.Line(Column.Copy([0, 1]), Column.Copy([0, 1]));
        var points = Points([double.NaN], [1]);
        var plain = Panel.Create(line, points);
        var colored = Panel.Create(line, points.WithColorValues([2]));

        CheckSame(Figure.Single(plain), Figure.Single(colored), new(46, 300));
        CheckSame(Figure.Grid(1, 2, plain, plain), Figure.Grid(1, 2, colored, colored), new(120, 300));
        CheckSame(Figure.Grid(1, 2, plain, plain), Figure.Grid(1, 2, colored, colored).WithSharedColorScale(), new(120, 300));

        static void CheckSame(Figure expected, Figure actual, SizeD size) =>
            Assert.Equal(SvgFile.Write(Layout(expected, size).Picture), SvgFile.Write(Layout(actual, size).Picture));
    }

    [Theory]
    [InlineData("Final measurement (at 2 hours)", null, true)]
    [InlineData("1", "Final measurement (at 2 hours)", true)]
    [InlineData("1", null, false)]
    public void ABarFollowsANarrowPlotAreaUnlessATextIsInTheWay(string tick, string? title, bool isInTheWay)
    {
        var x = Axis.Linear(new Range<int>(0, 1)).WithTicks([1], [tick]);
        var panel = Panel.Create(Points([0, 1], [0, 2]).WithColorValues([0, 10]))
            .WithX(title is null ? x : x.WithTitle(title))
            .WithY(Axis.Linear(new Range<int>(0, 2)))
            .WithEqualUnits()
            .WithColorScale(ColorScale.LowToHigh().WithTitle("Moisture in soil"));
        var size = new SizeD(600, 112);
        var layout = Layout(Figure.Single(panel), size);

        CheckBoxes(layout, size);
        var bar = Assert.Single(Bars(layout));
        var gap = bar.X - layout.Panels[0].PlotArea.Right;
        Assert.True(isInTheWay ? gap > 100 : gap < 20, $"The bar is {gap} from the plot area.");
    }

    [Fact]
    public void TheBarEndsInAPointOnlyWhereANumberIsOutside()
    {
        // The point is 10 units long. Three units beyond the limit it is still wide enough to hit in the middle.
        var limits = new Range<int>(0, 10);
        foreach (var (values, below, above) in new[] { (new[] { 0, 10 }, false, false), ([-1, 10], true, false), ([0, 11], false, true), ([-1, 11], true, true) })
        {
            var panel = Panel.Create(Points([0, 1], [0, 1]).WithColorValues(values)).WithColorScale(ColorScale.LowToHigh(limits));
            var layout = Layout(Figure.Single(panel));
            using var page = Render(layout);
            var (low, high) = (page.At(OnBar(layout, 0, 3)), page.At(OnBar(layout, 10, -3)));

            Assert.Equal((below, above), (low != Colors.White, high != Colors.White));
            if (below && above)
            {
                // A number outside has the color of the limit, and so does the end of the bar.
                AssertClose(page.At(Place(layout.Panels[0], 0, 0)), low);
                AssertClose(page.At(Place(layout.Panels[0], 1, 1)), high);
            }
        }
    }

    [Fact]
    public void LaterRowsAreOnTopWhateverTheirColor()
    {
        var layout = Layout(Figure.Single(Panel.Create(Points([0, 0, 0, 1], [0, 0, 0, 1]).WithColorValues([10, 0, 10, 0]))));
        using var page = Render(layout);

        AssertClose(page.At(OnBar(layout, 10, 2)), page.At(Place(layout.Panels[0], 0, 0)));
    }

    [Fact]
    public void ALineKeepsItsColorInTheLegendBesidePointsThatAreColored()
    {
        // Plot joins a line and points with one title in one entry.
        var points = Points([0, 1], [0, 1]).WithColorValues([0, 10]).WithTitle("Dose");
        var line = Mark.Line(Column.Copy([0, 1]), Column.Copy([0, 1])).WithTitle("Dose");
        foreach (var panel in new[] { Panel.Create(line, points), Panel.Create(points, line) })
        {
            var layout = Layout(Figure.Single(panel));
            using var page = Render(layout);
            var label = Assert.Single(layout.Labels, label => label.Role == LabelRole.Legend);
            var y = label.Box.Y + 5;
            var row = Enumerable.Range(8 * PixelsPerUnit, (int)((label.Box.X - 8) * PixelsPerUnit))
                .Select(x => page.At(new((x + 0.5) / PixelsPerUnit, y))).ToArray();

            Assert.Contains(_firstSeries, row);

            // The marker has the color of the axes.
            Assert.Contains(Colors.Black, row);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PlainAndColoredPointsWithOneTitleHaveASampleEach(bool coloredFirst)
    {
        var plain = Points([0, 1], [0, 1]).WithTitle("Dose");
        var colored = plain.WithColorValues([0, 10]);
        var line = Mark.Line(Column.Copy([0, 1]), Column.Copy([0, 1])).WithTitle("Dose");

        Rgba32[] expected = coloredFirst ? [Colors.Black, _firstSeries] : [_firstSeries, Colors.Black];
        Assert.Equal(expected, Samples(coloredFirst ? Panel.Create(colored, plain) : Panel.Create(plain, colored)));

        // A line still joins one of them.
        Assert.Equal(2, Samples(coloredFirst ? Panel.Create(colored, plain, line) : Panel.Create(plain, colored, line)).Length);

        static Rgba32[] Samples(Panel panel)
        {
            var layout = Layout(Figure.Single(panel));
            using var page = Render(layout);

            // The marker is in the middle of a sample of 24 units.
            return [.. layout.Labels.Where(label => label.Role == LabelRole.Legend).Select(label => page.At(new(label.Box.X - 4 - 12, label.Box.Y + 5)))];
        }
    }

    [Fact]
    public void AnInvisibleLayerPaintsNoPoint()
    {
        double?[] values = [0, null, 10];
        var panel = Panel.Create(Points([0, 1, 2], [0, 1, 2]).WithColorValues(Column.FromNullable(values)).WithOpacity(0));
        var layout = Layout(Figure.Single(panel));
        using var page = Render(layout);

        var center = Place(layout.Panels[0], 1, 1);
        Assert.All(Enumerable.Range(0, 24), step => Assert.Equal(Colors.White, page.At(new(center.X + (step / 4.0), center.Y))));
        Assert.Equal(Colors.White, page.At(Place(layout.Panels[0], 2, 2)));
    }

    [Fact]
    public void NothingChangesWithoutColorValues()
    {
        var panel = Panel.Create(Points([0, 1], [0, 1]).WithTitle("A"));
        Assert.Equal(Svg(Figure.Single(panel)), Svg(Figure.Single(panel.WithColorScale(ColorScale.Around(0, new Range<int>(-5, 5))))));

        // Nobody sees these limits, so it does not matter that they leave out the middle.
        Assert.Equal(Svg(Figure.Single(panel)), Svg(Figure.Single(panel.WithColorScale(ColorScale.Around(0, new Range<int>(1, 2))))));

        var grid = Figure.Grid(1, 2, panel, panel);
        Assert.Equal(Svg(grid), Svg(grid.WithSharedColorScale()));

        static string Svg(Figure figure) => SvgFile.Write(Layout(figure).Picture);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void NoTextLeavesThePageOrTouchesAnother()
    {
        double?[] values = [-12.5, null, 4, 40];
        var points = Points([0, 1, 2, 3], [0, 100, 200, 3000]).WithColorValues(Column.FromNullable(values));
        var limits = new Range<double>(-10, 30);
        var full = Panel.Create(points.WithTitle("Readings")).WithX(Axis.Linear().WithTitle("Across")).WithY(Axis.Linear().WithTitle("Up"))
            .WithColorScale(ColorScale.Around(0.0, limits).WithTitle("Water by weight"));
        var plain = Panel.Create(points).WithColorScale(ColorScale.Around(0.0, limits).WithTitle("Water by weight"));
        var square = plain.ReplaceLayer("layer-1", Points([0, 1, 2, 3], [0, 1, 2, 3]).WithColorValues(Column.FromNullable(values)));
        var line = Plots.Line([0, 1], [0, 100000]);
        Figure[] figures =
        [
            Figure.Single(full).WithTitle("A title of several words"),
            Figure.Single(plain),
            Figure.Single(square.WithEqualUnits()),
            Figure.Single(square.WithX(Axis.Linear().WithTitle("Distance from the bank").WithTicks([0, 3], ["the start", "the far end of it"]))
                .WithEqualUnits()),
            Figure.Grid(2, 2, full, line, null, plain).WithTitle("Four"),
            Figure.Grid(2, 2, full, line, null, plain).WithSharedX().WithSharedY(),
            Figure.Grid(2, 2, full, line, null, full).WithTitle("Four").WithSharedColorScale().WithSharedLegend(),
            Figure.Grid(2, 2, line, full, full, line).WithSharedColorScale().WithSharedX().WithSharedY(),
            Figure.Single(full).WithTitle("A title of several words").WithLegendPlacement(LegendPlacement.Right),
            Figure.Grid(2, 1, full, plain).WithSharedX().WithLegendPlacement(LegendPlacement.Right),
            Figure.Grid(2, 2, full, line, null, full).WithSharedColorScale().WithSharedLegend().WithLegendPlacement(LegendPlacement.Right),
        ];
        TextMeasurer[] measurers = [_text, new FixedTextMeasurer(3, 20, 5), new FixedTextMeasurer(0.7, 1, 0.3)];
        foreach (var figure in figures)
        {
            var fitted = 0;
            var last = "";
            var prepared = figure.Prepare(TestContext.Current.CancellationToken);
            foreach (var text in measurers)
            {
                for (var width = 40; width <= 1200; width = (width * 8 / 5) + 1)
                {
                    for (var height = 40; height <= 1200; height = (height * 8 / 5) + 1)
                    {
                        var size = new SizeD(width, height);
                        if (FigureLayout.Create(prepared, size, text, out var faults, TestContext.Current.CancellationToken) is not { } layout)
                        {
                            last = Assert.IsType<PlotDiagnostic>(faults[0]).Message;
                            continue;
                        }

                        CheckBoxes(layout, size);
                        fitted++;
                    }
                }
            }

            Assert.True(fitted > 40, $"Only {fitted} pages had room for {prepared.Summary} The last problem was: {last}");
        }
    }

    [Fact]
    public void PanelsWithACommonHorizontalAxisLeaveTheSameRoom()
    {
        var narrow = Panel.Create(Points([0, 1], [0, 1]).WithColorValues([0, 1]));
        var wide = Panel.Create(Points([0, 1], [0, 1]).WithColorValues([0, 10000000]));
        var layout = Layout(Figure.Grid(3, 1, narrow, wide, Plots.Line([0, 1], [0, 1])).WithSharedX());

        Assert.Single(layout.Panels.Select(panel => (panel.PlotArea.X, panel.PlotArea.Width)).Distinct());
    }

    [Fact]
    public void ASharedBarSpansTheGridAndLeavesEveryPanelTheSameWidth()
    {
        var panel = Panel.Create(Points([0, 1], [0, 1]).WithColorValues([0, 10]));
        var layout = Layout(Figure.Grid(2, 2, panel, panel, panel, panel).WithSharedColorScale());

        Assert.Single(layout.Panels.Select(place => place.PlotArea.Width).Distinct());

        // The label at the upper limit is 10 high. The plot area starts at the margin, so the bar starts half a label below it.
        Assert.Equal(8, layout.Panels[0].PlotArea.Y);
        Assert.Equal(8 + 5, Middle(layout, 10), 1e-9);
        Assert.Equal(layout.Panels[2].PlotArea.Bottom, Middle(layout, 0), 1e-9);
        Assert.All(layout.Panels, place => Assert.True(place.Bounds.Right < OnBar(layout, 0).X - 6));
    }

    [Fact]
    public void ATallLetterInTheTitleGetsItsRoomInEitherBar()
    {
        // The mathematical italic letter comes from a fallback font with taller lines.
        var style = new TextStyle(DejaVuSans.Regular, 12) { FallbackFaces = [NotoSansMath.Regular] };
        var (plain, _) = Measure("x");
        var (own, shared) = Measure("\U0001D465");

        Assert.True(own > plain, $"The lines are {own} and {plain} high.");
        Assert.Equal(own, shared);

        (double Own, double Shared) Measure(string title)
        {
            var panel = Panel.Create(Points([0, 1], [0, 1]).WithColorValues([0, 10])).WithColorScale(ColorScale.LowToHigh().WithTitle(title));
            return (Line(Figure.Single(panel)), Line(Figure.Grid(1, 2, panel, panel).WithSharedColorScale()));
        }

        double Line(Figure figure)
        {
            var layout = figure.Prepare().Layout(_page, style, CultureInfo.InvariantCulture, TestContext.Current.CancellationToken);
            return Assert.Single(layout.Labels, label => label.Role == LabelRole.ColorTitle).Box.Width;
        }
    }

    [Fact]
    public void AnotherPageSizeKeepsTheLimitsAndTheColors()
    {
        var figure = Figure.Single(Panel.Create(Points([0, 1, 2], [0, 1, 2]).WithColorValues([0, 5, 10])));
        foreach (var size in new SizeD[] { new(200, 150), new(600, 400), new(1500, 1000) })
        {
            var layout = Layout(figure, size);
            using var page = Render(layout);
            Assert.Equal((0, 10), Ends(layout));
            Assert.Equal(
                [new Rgba32(0xaf, 0x8d, 0x44, 255), new Rgba32(0x4f, 0x5d, 0x5e, 255), new Rgba32(0x00, 0x29, 0x4c, 255)],
                Enumerable.Range(0, 3).Select(i => page.At(Place(layout.Panels[0], i, i))));
        }
    }

    [Fact]
    public void ABarWithTooLittleRoomIsReported()
    {
        var panel = Panel.Create(Points([0, 1], [0, 1]).WithColorValues([0, 10]))
            .WithColorScale(ColorScale.LowToHigh().WithTitle("Moisture"));

        // The title is one word of 48 units. The two margins leave 47 of 63. Two lines of ticks need less.
        Assert.Equal(
            "The title of the color bar of panel 'panel-1', 'Moisture', needs 48 units of height, but the page of 400 by 63 leaves 47. "
            + "Use a larger page or smaller text.",
            Assert.Single(Fail(Figure.Single(panel), new(400, 63)), fault => fault.Channel == "color").Message);
        Assert.DoesNotContain(Fail(Figure.Single(panel), new(20, 64)), fault => fault.Message.Contains("title of the color bar", StringComparison.Ordinal));

        // A bar of 12, a tick and a gap of 9, labels of 24 for "10.0" and a title of 4 + 10 make 59. Two margins and a gap take 32.
        var fault = Assert.Single(Fail(Figure.Single(panel), new(90, 300)), fault => fault.Channel == "color");
        Assert.Equal(
            (PlotDiagnosticCode.NotEnoughSpace,
                "The color bar of panel 'panel-1' needs 59 units of width, but the page of 90 by 300 leaves 58. Use a larger page or smaller text."),
            (fault.Code, fault.Message));

        // The shared bar of a grid belongs to no panel.
        var shared = Assert.Single(
            Fail(Figure.Grid(1, 2, panel, panel).WithSharedColorScale(), new(90, 300)), fault => fault.Channel == "color");
        Assert.Null(shared.Panel);
        Assert.Contains("The color bar of the grid needs 59 units of width", shared.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ALongColumnNameSaysHowToReplaceIt()
    {
        var series = new Series<double>([0, 10]).WithName("volumetric_water_content");
        var panel = Panel.Create(Points([0, 1], [0, 1]).WithColorValues(Column.FromSeries(series)));

        var fault = Assert.Single(Fail(Figure.Single(panel), new(400, 120)), fault => fault.Channel == "color");
        Assert.EndsWith("Replace it with ColorScale.WithTitle, or hide it with an empty title.", fault.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAxisWithoutRoomNamesTheSpaceBesideTheBar()
    {
        var panel = Panel.Create(Points([0, 1], [0, 1]).WithColorValues([0, 10]));

        // The page leaves the axes 100 - 45 - 16 units.
        var fault = Assert.Single(Fail(Figure.Single(panel), new(100, 300)));
        Assert.Equal("x", fault.Channel);
        Assert.Contains("the space beside the color bar of 39 by 300 leaves", fault.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ALayoutWritesTheSamePngAsItsFigure()
    {
        var figure = Axiotypic.Plot.FSharp.Tests.Gallery.sharedColors();
        using var direct = new MemoryStream();
        using var reused = new MemoryStream();
        figure.WritePng(direct, 0.5, TestContext.Current.CancellationToken);
        figure.Layout(TestContext.Current.CancellationToken).WritePng(reused, 0.5, TestContext.Current.CancellationToken);

        Assert.NotEqual(0, direct.Length);
        Assert.Equal(direct.ToArray(), reused.ToArray());
    }

    private static void CheckBoxes(PlotLayout layout, SizeD page)
    {
        var boxes = layout.Labels.Select(label => label.Box).Concat(Bars(layout)).Concat(layout.Panels.Select(panel => panel.PlotArea)).ToArray();
        for (var i = 0; i < boxes.Length; i++)
        {
            var box = boxes[i];
            Assert.True(
                box.X > 7.999 && box.Y > 7.999 && box.Right < page.Width - 7.999 && box.Bottom < page.Height - 7.999,
                $"Box {i} is at {box} on a page of {page}.");
            for (var j = 0; j < i; j++)
            {
                var across = Math.Min(box.Right, boxes[j].Right) - Math.Max(box.X, boxes[j].X);
                var down = Math.Min(box.Bottom, boxes[j].Bottom) - Math.Max(box.Y, boxes[j].Y);
                Assert.False(across > 0.001 && down > 0.001, $"Boxes {j} and {i} overlap on a page of {page}: {string.Join(", ", layout.Labels.Select(label => $"{label.Role} {label.Text} {label.Box}"))} {boxes[^1]}");
            }
        }
    }

    private static Layer Points<TX, TY>(TX[] x, TY[] y)
        where TX : notnull
        where TY : notnull => Mark.Points(Column.Copy(x), Column.Copy(y));

    private static PlotLayout Layout(Figure figure, SizeD? size = null)
    {
        var layout = FigureLayout.Create(figure.Prepare(), size ?? _page, _text, out var faults);
        Assert.Empty(faults.Select(fault => fault.Message));
        return layout!;
    }

    private static ImmutableArray<PlotDiagnostic> Fail(Figure figure, SizeD size)
    {
        Assert.Null(FigureLayout.Create(figure.Prepare(), size, _text, out var faults));
        return faults;
    }

    private static IEnumerable<string> Texts(PlotLayout layout, LabelRole role) =>
        layout.Labels.Where(label => label.Role == role).Select(label => label.Text);

    private static (double First, double Last) Ends(PlotLayout layout)
    {
        var ticks = layout.Labels.Where(label => label.Role == LabelRole.ColorTick).Select(Number).ToArray();
        return (ticks[0], ticks[^1]);
    }

    /// <summary>Finds each bar from its tick labels, without the points at its ends. From one bar to the next, the labels go down again.</summary>
    private static List<RectD> Bars(PlotLayout layout)
    {
        var bars = new List<RectD>();
        PlacedLabel? previous = null;
        foreach (var label in layout.Labels.Where(label => label.Role == LabelRole.ColorTick))
        {
            // From left to right there are a bar of 12 units, a tick of 5 and a gap of 4.
            var box = label.Box;
            var (left, y) = (box.X - 4 - 5 - 12, box.Y + (box.Height / 2));
            if (previous is { } last && box.Y < last.Box.Y && box.X == last.Box.X)
            {
                bars[^1] = new(left, y, 12, bars[^1].Bottom - y);
            }
            else
            {
                bars.Add(new(left, y, 12, 0));
            }

            previous = label;
        }

        return bars;
    }

    private static double Number(PlacedLabel label) => double.Parse(label.Text, CultureInfo.InvariantCulture);

    private static PointD Place(PanelLayout panel, int x, int y) => new(panel.X!.ToPosition(x), panel.Y!.ToPosition(y));

    private static double Middle(PlotLayout layout, int tick) => OnBar(layout, tick).Y;

    /// <summary>Finds the middle of the bar at the height of a number, on a straight line through the outer two tick labels.</summary>
    private static PointD OnBar(PlotLayout layout, int value, double down = 0)
    {
        // From left to right there are a bar of 12 units, a tick of 5 and a gap of 4.
        var ticks = layout.Labels.Where(label => label.Role == LabelRole.ColorTick).ToArray();
        var (first, last) = (ticks[0], ticks[^1]);
        var share = (value - Number(first)) / (Number(last) - Number(first));
        return new(first.Box.X - 4 - 5 - 6, first.Box.Y + (share * (last.Box.Y - first.Box.Y)) + (first.Box.Height / 2) + down);
    }

    /// <summary>Compares colors that can be a level or two apart, because a pixel of the bar has a height.</summary>
    private static void AssertClose(Rgba32 expected, Rgba32 actual)
    {
        var difference = Math.Max(Math.Abs(expected.R - actual.R), Math.Max(Math.Abs(expected.G - actual.G), Math.Abs(expected.B - actual.B)));
        Assert.True(difference <= 5, $"Expected {expected} and found {actual}.");
    }

    private static Page Render(PlotLayout layout) =>
        new(layout.ToBitmap(PixelsPerUnit, TestContext.Current.CancellationToken));

    private sealed class Page : IDisposable
    {
        private readonly RasterBitmap _bitmap;
        private readonly byte[] _pixels;

        public Page(RasterBitmap bitmap)
        {
            _bitmap = bitmap;
            _pixels = new byte[bitmap.Width * bitmap.Height * 4];
            bitmap.CopyPixelsTo(_pixels, bitmap.Width * 4);
        }

        public Rgba32 At(PointD point)
        {
            var start = 4 * (((int)(point.Y * PixelsPerUnit) * _bitmap.Width) + (int)(point.X * PixelsPerUnit));
            return new(_pixels[start], _pixels[start + 1], _pixels[start + 2], _pixels[start + 3]);
        }

        public void Dispose() => _bitmap.Dispose();
    }
}
