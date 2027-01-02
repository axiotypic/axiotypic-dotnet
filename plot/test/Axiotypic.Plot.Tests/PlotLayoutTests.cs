// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Xml.Linq;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;
using Axiotypic.Testing;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

public class PlotLayoutTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // A position is a few hundred units and takes a handful of roundings, each off by less than 1e-13.
    private const double Tolerance = 1e-11;

    private static readonly FixedTextMeasurer _text = new();
    private static readonly Range<int> _ten = new(0, 10);

    /// <summary>
    /// The page is as large as a plot area of 300 by 200 needs. Beside it are a margin of 8, a title of 10 + 4, two digits of
    /// 6 and a gap and a tick of 4 + 5, which makes 43. On the right are half of "10" and a margin, 6 + 8. Above it are the
    /// margin and a title, 8 + 14. The highest label is low enough to need nothing there. Below it are a tick and a gap, a label, a
    /// title and the margin, 9 + 10 + 14 + 8.
    /// </summary>
    private static readonly SizeD _page = new(357, 263);

    [Fact]
    public void ADrawingNamesEachLayerInsideItsPanelEvenWhenItShowsNothing()
    {
        var bars = Panel.Create(
            Mark.Bars(["A", "B"], [1, 2]).WithKey("first"), Mark.Bars(["A", "B"], [0, 0]).WithKey("none"), Mark.RuleY(1));
        var hidden = Panel.Create(Mark.Bars(["A"], [1]).WithOpacity(0));
        var figure = Figure.Grid(1, 2, bars, hidden);

        // On a transparent page, only the axes and their labels are left of the second panel.
        foreach (var shown in new[] { figure, figure.WithBackground(Colors.Transparent) })
        {
            var sink = new NameSink();
            shown.Layout(cancellationToken: Token).Picture.Replay(sink);

            Assert.Equal(
                ["panel-1", "panel-1/first", "panel-1/none", "panel-1/layer-3", "panel-2", "panel-2/layer-1"], sink.Names);
        }
    }

    [Fact]
    public void ATextLayerHasItsLabelsInItsOwnPart()
    {
        var names = Mark.Text([1, 2, 3], [1, 2, 1], ["Ashby", null, "Brook"]);
        var panel = Plots.Points([1, 2, 3], [1, 2, 1])
            .Add(names.WithKey("names")).Add(names.WithKey("hidden").WithOpacity(0));

        var sink = new NameSink();
        Figure.Single(panel).Layout(cancellationToken: Token).Picture.Replay(sink);

        Assert.Equal(["panel-1", "panel-1/layer-1", "panel-1/names", "panel-1/hidden"], sink.Names);
        var labels = sink.Texts.ToLookup(text => text.Part, text => text.Text);
        Assert.Equal(["Ashby", "Brook"], labels["panel-1/names"]);
        Assert.Empty(labels["panel-1/hidden"]);

        // The labels of the ticks belong to the panel.
        Assert.Contains("2.00", labels["panel-1"]);
    }

    [Fact]
    public void ALayerWithTheKeyOfAPanelHasAnotherNameInTheDrawing()
    {
        var bars = Mark.Bars(["A", "B"], [1, 2]);
        var plain = Panel.Create(bars.WithKey("bars"));
        var misleading = Panel.Create(bars.WithKey("panel-1"));
        var axes = Paths(plain, "panel-1/bars");

        // Only the bars turn into a bitmap, and only those of the panel that the name gives.
        Assert.NotEqual(0, axes);
        Assert.Equal(axes, Paths(misleading, "panel-1/panel-1"));
        Assert.Equal(0, Paths(misleading, "panel-1"));
        var pair = Figure.Grid(1, 2, plain, plain).Layout(cancellationToken: Token).Picture;
        Assert.Single(Write(pair, "panel-2/bars").Descendants(), element => element.Name.LocalName == "image");

        // The tick labels are paths inside groups or shared definitions. Count the paths that stand in the drawing itself.
        static int Paths(Panel panel, string part) =>
            Write(Figure.Single(panel).Layout(cancellationToken: Token).Picture, part).Root!.Elements()
                .Count(element => element.Name.LocalName == "path");

        static XDocument Write(Picture picture, string part)
        {
            using var stream = new MemoryStream();
            MixedSvgWriter.Write(picture, stream, [part], scale: 1);
            stream.Position = 0;
            return XDocument.Load(stream);
        }
    }

    [Fact]
    public void ACategoryLabelMustFitEvenWhenItHasNoNeighbors()
    {
        var prepared = Figure.Single(Plots.Bars(["A_single_category"], [1])).Prepare(Token);

        // The 102-unit label is one word. It needs a page of at least 118 units including the margins, and it is too long to turn.
        Assert.Null(FigureLayout.Create(prepared, new(117, 100), _text, out var faults, Token));
        var fault = Assert.Single(faults);
        Assert.Equal(PlotDiagnosticCode.NotEnoughSpace, fault.Code);
        Assert.Equal("x", fault.Channel);
        Assert.Contains("'A_single_category'", fault.Message, StringComparison.Ordinal);
        var page = new SizeD(118, 100);
        var layout = FigureLayout.Create(prepared, page, _text, out _, Token);
        Assert.NotNull(layout);
        CheckLabels(layout, page);
    }

    [Fact]
    public void SmallTextLeavesRoomForAdjacentLegendSamples()
    {
        var first = Mark.RuleY(0).WithTitle("Low").WithLineWidth(8);
        var second = Mark.RuleY(1).WithTitle("High").WithLineWidth(8);
        // Beside the plot, the samples are one above the other.
        var prepared = Figure.Single(Panel.Create(first, second)).WithLegendPlacement(LegendPlacement.Right).Prepare(Token);
        var layout = FigureLayout.Create(prepared, _page, new FixedTextMeasurer(1, 1, 1), out _, Token);
        Assert.NotNull(layout);
        var labels = layout.Labels.Where(label => label.Role == LabelRole.Legend).ToArray();
        Assert.Equal(2, labels.Length);
        // The strokes are centered on their labels. Each reaches four units into the gap.
        Assert.True(labels[1].Box.Y - labels[0].Box.Y > 8);
        CheckLabels(layout, _page);

        // The marker is a downward triangle. Its corners at (±3, -3) and (0, 4) grow to the area of a disc with a radius
        // of three, and its outline is 1.5 units wide. The page has eight units of padding.
        var reach = (4 * Math.Sqrt(9 * Math.PI / 21)) + 1.5;
        var points = Panel.Create(Mark.Points(Column.Copy([0]), Column.Copy([1])).WithTitle("Point").WithMarker(MarkerShape.InvertedTriangle));
        var markers = FigureLayout.Create(Figure.Single(points).Prepare(Token), _page, new FixedTextMeasurer(1, 1, 1), out _, Token);
        Assert.NotNull(markers);
        var box = Assert.Single(markers.Labels, label => label.Role == LabelRole.Legend).Box;
        Assert.True(box.Y + (box.Height / 2) + reach <= _page.Height - 8 + Tolerance);
    }

    [Fact]
    public void TheVerticalTitleLeavesRoomForTheLegendSample()
    {
        var panel = Panel.Create(Mark.RuleY(1).WithTitle("Target")).WithY(Axis.Linear().WithTitle("A_long_title"));
        var prepared = Figure.Single(panel).Prepare(Token);

        // The vertical title is one word, so it needs 72 units. The two margins need 16 and the legend 14.
        Assert.Null(FigureLayout.Create(prepared, new(200, 101), _text, out var faults, Token));
        var fault = Assert.Single(faults);
        Assert.Equal(PlotDiagnosticCode.NotEnoughSpace, fault.Code);
        Assert.Equal("y", fault.Channel);
        var layout = FigureLayout.Create(prepared, new(200, 102), _text, out _, Token);
        Assert.NotNull(layout);
        var title = Assert.Single(layout.Labels, label => label.Role == LabelRole.YTitle);
        var legend = Assert.Single(layout.Labels, label => label.Role == LabelRole.Legend);
        Assert.True(title.Box.Bottom < legend.Box.Y);
    }

    [Fact]
    public void ThePointAtOneSitsThirtyUnitsIntoAPlotAreaOfThreeHundred()
    {
        var layout = Layout(Fit(), _page);

        var panel = Assert.Single(layout.Panels);
        Assert.Equal("panel-1", panel.Key);
        AssertEqual(new(43, 22, 300, 200), panel.PlotArea);
        Assert.Equal(30, panel.X!.ToPosition(1) - panel.PlotArea.X, Tolerance);

        // The first observation is at 10, which is 17 of 29 units above the lowest value.
        Assert.Equal(222 - (200 * 17 / 29.0), panel.Y!.ToPosition(10.0), Tolerance);

        // The drawing agrees with the transforms.
        var points = SvgFile.Read(layout.Picture).Points;
        Assert.Equal([43, 73, 343], points.Select(point => point.X));
        Assert.Equal([104.759, 222, 22], points.Select(point => point.Y));
    }

    [Fact]
    public void TheWholePageMatchesItsExpectedFile()
    {
        // This also checks that the bytes are the same on every platform that runs the tests. The line starts at (0, 1) and
        // ends at (10, 21), so it goes from 222 − 200 × 8 / 29 to 222 − 200 × 28 / 29.
        const string expected = """
            <?xml version="1.0" encoding="utf-8"?>
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="357" height="263" viewBox="0 0 357 263">
              <defs>
                <path id="symbol1" d="M3 0C3 0.796 2.684 1.559 2.121 2.121C1.559 2.684 0.796 3 0 3C-0.796 3 -1.559 2.684 -2.121 2.121C-2.684 1.559 -3 0.796 -3 0C-3 -0.796 -2.684 -1.559 -2.121 -2.121C-1.559 -2.684 -0.796 -3 0 -3C0.796 -3 1.559 -2.684 2.121 -2.121C2.684 -1.559 3 -0.796 3 0Z" />
              </defs>
              <path d="M0 0L357 0L357 263L0 263Z" fill="#ffffff" />
              <path d="M43 22L43 222L343 222M43 222L43 227M103 222L103 227M163 222L163 227M223 222L223 227M283 222L283 227M343 222L343 227M43 173.724L38 173.724M43 104.759L38 104.759M43 35.793L38 35.793" fill="none" stroke="#000000" stroke-width="1" />
              <g fill="#0072b2">
                <use xlink:href="#symbol1" x="43" y="104.759" />
                <use xlink:href="#symbol1" x="73" y="222" />
                <use xlink:href="#symbol1" x="343" y="22" />
              </g>
              <path d="M43 166.828L343 28.897" fill="none" stroke="#d55e00" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" />
            </svg>

            """;

        Assert.Equal(expected.ReplaceLineEndings("\n"), SvgFile.Write(Layout(Fit(), _page).Picture));
    }

    [Fact]
    public void TheFileDoesNotDependOnTheCulture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            // This culture writes a decimal comma and another minus sign.
            CultureInfo.CurrentCulture = new CultureInfo("sv-SE");
            TheWholePageMatchesItsExpectedFile();
            EveryFaultIsReportedAtOnce();
            Assert.Equal(["0", "10", "20"], Labels(Layout(Fit(), _page), LabelRole.YTick));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void EveryTextHasItsOwnRoom()
    {
        var layout = Layout(Fit(), _page);

        Assert.Equal(["Response by dose", "Dose", "Response"], layout.Labels.Take(3).Select(label => label.Text));
        Assert.Equal(["0", "2", "4", "6", "8", "10"], Labels(layout, LabelRole.XTick));
        Assert.Equal(["0", "10", "20"], Labels(layout, LabelRole.YTick));

        // Each title is centered on the plot area, whose center is (193, 122).
        AssertLabel(layout, "Response by dose", new(193 - 48, 8, 96, 10), new(145, 16));
        AssertLabel(layout, "Dose", new(193 - 12, 245, 24, 10), new(181, 253));

        // This one reads upward, so its baseline starts at the bottom.
        AssertLabel(layout, "Response", new(8, 122 - 24, 10, 48), new(16, 146));

        // The tick at 2 is a fifth of the way along. The one at 20 is 27 of 29 units up.
        AssertLabel(layout, "2", new(103 - 3, 231, 6, 10), new(100, 239));
        AssertLabel(layout, "20", new(43 - 9 - 12, 222 - (200 * 27 / 29.0) - 5, 12, 10), new(22, 222 - (200 * 27 / 29.0) + 3));
    }

    [Fact]
    public void LabelsNeverOverlapOrLeaveThePageAtAnySize()
    {
        Figure[] figures =
        [
            Fit(),
            Figure.Single(Plots.Line([0.001, 0.002], [-123456.0, 5])),
            Figure.Single(Plots.Points([1L << 53, (1L << 53) + 1], [double.MaxValue, -double.MaxValue]).WithY(Axis.Linear().WithTitle("Wide"))),
            Figure.Single(Plots.Points([1000000000, 1000000010], [0, 5])),
            Figure.Single(Plots.Points([-0.5m, 99.5m], [double.Epsilon, 3 * double.Epsilon])).WithTitle("Small"),
        ];
        TextMeasurer[] measurers = [_text, new FixedTextMeasurer(12, 40, 10), new FixedTextMeasurer(0.7, 1, 0.3)];
        var fitted = 0;
        foreach (var figure in figures)
        {
            var prepared = figure.Prepare(Token);
            foreach (var text in measurers)
            {
                for (var width = 5; width <= 1200; width = (width * 3 / 2) + 1)
                {
                    for (var height = 5; height <= 900; height = (height * 3 / 2) + 1)
                    {
                        if (FigureLayout.Create(prepared, new(width, height), text, out var faults, Token) is not { } layout)
                        {
                            Assert.NotEmpty(faults);
                            continue;
                        }

                        Assert.Empty(faults);
                        CheckLabels(layout, new(width, height));
                        fitted++;
                    }
                }
            }
        }

        Assert.True(fitted > 500, $"Only {fitted} pages had room.");
    }

    [Fact]
    public void ANarrowPageGetsFewerTicksThenADiagnostic()
    {
        // Quarters need labels of 3 and 4 characters 26 apart, so 4 × 26 units. Halves need 5 + (6 + 12) / 2 = 14 apart, so 28.
        // The two ends need 14. The margins take 8 + 6 + 9 on the left and 6 + 8 on the right.
        const int margins = 37;
        AssertTicks(margins + 104, ["0.0", "2.5", "5.0", "7.5", "10.0"], extra: 6);
        AssertTicks(margins + 28, ["0", "5", "10"]);
        AssertTicks(margins + 27, ["0", "10"]);
        AssertTicks(margins + 14, ["0", "10"]);

        var faults = Fail(Ends(), new(margins + 13, 300));
        Assert.Equal(
            "The x axis of panel 'panel-1' needs 14 units of width to show 2 tick labels, but the page of 50 by 300 leaves 13. " +
            "Use a larger page or smaller text.",
            Assert.Single(faults).Message);

        // The other axis has room, so it keeps its ticks.
        static void AssertTicks(double width, string[] expected, double extra = 0)
        {
            // "10.0" is 12 units longer than "10", so half of it needs 6 more.
            var layout = Layout(Ends(), new(width + extra, 300));
            Assert.Equal(expected, Labels(layout, LabelRole.XTick));
            Assert.Equal(["0", "1", "2", "3", "4", "5"], Labels(layout, LabelRole.YTick));
        }

        static Figure Ends()
        {
            return Figure.Single(Plots.Points([0, 10], [0, 5]).WithoutMargins());
        }
    }

    [Fact]
    public void ANarrowPageTakesMoreTicksWhenTheirLabelsAreShorter()
    {
        // The largest step with two ticks is 2.5. Its labels of 3 characters need 23 units for each 2.5 of the 8.5. The labels of
        // a step of 2 need 11 for each 2, which comes to 46.75. The margins take 8 + 6 + 9 and 8, and the tick at 8 is far enough
        // from the end for its label.
        var figure = Figure.Single(Plots.Points([0.5, 9.0], [0, 5]).WithoutMargins());

        Assert.Equal(["2", "4", "6", "8"], Labels(Layout(figure, new(78, 300)), LabelRole.XTick));
        Assert.Equal(
            "The x axis of panel 'panel-1' needs 47 units of width to show 4 tick labels, but the page of 77 by 300 leaves 46. " +
            "Use a larger page or smaller text.",
            Assert.Single(Fail(figure, new(77, 300))).Message);
    }

    [Theory]
    [InlineData("8.235", "8.631", 77, "8.25 8.50")]
    [InlineData("26.507", "27.311", 148, "26.6 26.8 27.0 27.2")]
    [InlineData("-60.382", "-20.525", 73, "-50 -25")]
    public void TheThirdAttemptCountsBothTheAxisAndTheLabelsPastItsEnd(string start, string end, int width, string expected)
    {
        // In the first two, another step needs a shorter axis, but its last label reaches past the end and off the page. In the
        // third, another step has less past the end, but needs a longer axis.
        decimal[] x = [decimal.Parse(start, CultureInfo.InvariantCulture), decimal.Parse(end, CultureInfo.InvariantCulture)];

        Assert.Equal(
            expected, string.Join(' ', Labels(Layout(Figure.Single(Plots.Points(x, [0, 5]).WithoutMargins()), new(width, 300)), LabelRole.XTick)));
    }

    [Fact]
    public void CategoryTicksCanShareANarrowPageWithShorterVerticalLabels()
    {
        var figure = Figure.Single(Plots.Bars(["A", "B"], [0, 5]));

        // At this height the vertical axis starts with halves. Dropping the decimals frees
        // 12 units, enough to set the two category labels 11 units apart.
        var narrow = Layout(figure, new(64, 200));
        var tall = Layout(figure, new(64, 700));
        Assert.Equal(Labels(narrow, LabelRole.XTick), Labels(tall, LabelRole.XTick));
        Assert.Equal(["0", "1", "2", "3", "4", "5"], Labels(tall, LabelRole.YTick));
        CheckLabels(tall, new(64, 700));
    }

    [Fact]
    public void AnAxisWithoutTicksStillLeavesRoomForShorterVerticalLabels()
    {
        var figure = Figure.Single(Panel.Create(Mark.RuleY(0), Mark.RuleY(5)));
        var layout = Layout(figure, new(40, 700));
        Assert.Null(layout.Panels[0].X);
        CheckLabels(layout, new(40, 700));
    }

    [Fact]
    public void ATallerPageIsNotRefusedForItsLongerLabels()
    {
        // A tall page has room for a step of 0.5 on the vertical axis. Those labels leave too little beside them.
        var prepared = Figure.Single(Plots.Points([0, 10], [0, 5]).WithoutMargins()).Prepare(Token);
        var style = new TextStyle(DejaVuSans.Regular, 12);

        for (var height = 100; height < 2000; height += 20)
        {
            Assert.True(prepared.TryLayout(new(65, height), style, out _, out _), $"A page {height} high was refused.");
        }

        // When the longer labels do fit, the axis keeps them.
        Assert.True(prepared.TryLayout(new(640, 640), style, out var wide, out _));
        Assert.Contains("0.5", Labels(wide, LabelRole.YTick));
    }

    [Fact]
    public void AVerticalAxisGivesUpItsLongLabelsOnlyWhenItMust()
    {
        // The labels with a decimal are 12 units longer. Beside them, the labels 0 and 10 need 14 units, with 6 + 8 on the right.
        var figure = Figure.Single(Plots.Points([0, 10], [0, 5]).WithoutMargins());
        const int width = 8 + 18 + 9 + 14 + 6 + 8;

        var kept = Layout(figure, new(width, 700));
        Assert.Equal(["0", "10"], Labels(kept, LabelRole.XTick));
        Assert.Equal(11, Labels(kept, LabelRole.YTick).Count());

        // It then has as many of the short labels as it can.
        var shortened = Layout(figure, new(width - 1, 700));
        Assert.Equal(["0", "10"], Labels(shortened, LabelRole.XTick));
        Assert.Equal(["0", "1", "2", "3", "4", "5"], Labels(shortened, LabelRole.YTick));
    }

    [Theory]
    [InlineData("35.625", "47.705", "100015", "100024.45", 6, 8, 2, true, 117, 84.967)] // shorter labels, but too many for the height
    [InlineData("100010", "100013.92", "-30.375", "-18.405", 12, 40, 10, false, 253.72, 1190)] // the best step changes with the room
    public void ThePagesThatWereHardestToFitAreDrawn(
        string xStart, string xEnd, string yStart, string yEnd, double advance, double ascent, double descent, bool hasTitle, double width, double height)
    {
        var y = hasTitle ? Axis.Linear().WithTitle("T") : Axis.Linear();
        var panel = Plots.Points([Number(xStart), Number(xEnd)], [Number(yStart), Number(yEnd)]).WithY(y).WithoutMargins();
        var page = new SizeD(width, height);

        var layout = FigureLayout.Create(
            Figure.Single(panel).Prepare(Token), page, new FixedTextMeasurer(advance, ascent, descent), out var faults, Token);

        Assert.Empty(faults.Select(fault => fault.Message));
        CheckLabels(layout!, page);

        static decimal Number(string text)
        {
            return decimal.Parse(text, CultureInfo.InvariantCulture);
        }
    }

    [Fact]
    public void AFirstLabelInsideThePlotAreaNeedsNoRoomBesideIt()
    {
        // The ticks are at a quarter and at three quarters, so half of a label fits before the first one and after the last.
        var prepared = Figure.Single(Plots.Points([100005, 100025], [0, 5]).WithoutMargins()).Prepare(Token);

        Assert.True(prepared.TryLayout(new(144, 360), new(DejaVuSans.Regular, 12), out var layout, out _));
        Assert.Equal(["100010", "100020"], Labels(layout, LabelRole.XTick));
        CheckLabels(layout, new(144, 360));
    }

    [Fact]
    public void ALowPageNeedsNoRoomForLabelsThatAreNotThere()
    {
        // As for the horizontal axis, but upright. Lines are 50 high, and the labels are at a quarter and at three quarters.
        var text = new FixedTextMeasurer(6, 40, 10);
        var prepared = Figure.Single(Plots.Points([0, 5], [5, 25]).WithoutMargins()).Prepare(Token);

        // The two labels need 100 units. Below them are a tick and a gap, a label and the margin, and above them only the margin.
        var layout = FigureLayout.Create(prepared, new(400, 100 + 8 + 9 + 50 + 8), text, out _, Token);
        Assert.NotNull(layout);
        Assert.Equal(["10", "20"], Labels(layout, LabelRole.YTick));
        AssertEqual(new(29, 8, layout.Panels[0].PlotArea.Width, 100), layout.Panels[0].PlotArea);
        Assert.Null(FigureLayout.Create(prepared, new(400, 100 + 8 + 9 + 50 + 7), text, out _, Token));
    }

    [Theory]
    [InlineData(640, 480)]
    [InlineData(640, 1e18)]
    [InlineData(1e18, 640)]
    [InlineData(333.3, 777.7)]
    public void TheLimitsAreExactlyAtTheEdges(double width, double height)
    {
        var layout = Figure.Single(Plots.Points([0, 1], [0, 1]).WithoutMargins()).Prepare(Token).Layout(
            new(width, height), new(DejaVuSans.Regular, 12), CultureInfo.InvariantCulture, Token);
        var (area, x, y) = (layout.Panels[0].PlotArea, layout.Panels[0].X!, layout.Panels[0].Y!);

        Assert.Equal((area.X, area.Right), (x.ToPosition(0), x.ToPosition(1)));
        Assert.Equal((area.Bottom, area.Y), (y.ToPosition(0), y.ToPosition(1)));

        // A label at the top reaches half a line above the edge, and is still on the page.
        Assert.All(layout.Labels, label => Assert.True(label.Box.X >= 7.999 && label.Box.Y >= 7.999, $"{label}"));
        // The ticks at the two ends of the vertical axis are painted there too.
        var painted = SvgFile.Write(layout.Picture);
        Assert.Contains(
            string.Create(CultureInfo.InvariantCulture, $"M{area.X:0.###} {area.Y:0.###}L{area.X - 5:0.###} {area.Y:0.###}"),
            painted,
            StringComparison.Ordinal);
        if (width < 1000 && height < 1000)
        {
            // The file has three decimals.
            Assert.Equal([area.Bottom, area.Y], SvgFile.Read(layout.Picture).Points.Select(point => point.Y), (a, b) => Math.Abs(a - b) < 0.001);
        }
    }

    [Fact]
    public void AValueJustOutsideTheLimitsCanHaveAPositionOnTheEdge()
    {
        var layout = Layout(
            Figure.Single(Plots.Points([-double.Epsilon, 0.5], [0, 1]).WithX(Axis.Linear(new Range<int>(0, 1)))), new(640, 480));

        Assert.Equal(layout.Panels[0].PlotArea.X, layout.Panels[0].X!.ToPosition(-double.Epsilon));
        Assert.Single(SvgFile.Read(layout.Picture).Points);
    }

    [Fact]
    public void APageIsRefusedOnlyWhenNoPairOfStepsFits()
    {
        TextMeasurer[] measurers = [_text, new FixedTextMeasurer(12, 40, 10), new FixedTextMeasurer(3, 2, 1), new FixedTextMeasurer(9, 9, 3)];
        var random = new Philox(317);
        var edges = 0;
        for (var i = 0; i < 500; i++)
        {
            var text = measurers[i % measurers.Length];
            var (x, y) = (PickLimits(), PickLimits());
            var line = (decimal)(text.Ascent + text.Descent);
            var scale = Math.Max(1, line / 10);
            var (width, height) = (Pick(60, 400) * scale, Pick(60, 400) * scale);
            var (title, xTitle, yTitle) = (Pick(0, 3) == 0, Pick(0, 3) == 0, Pick(0, 3) == 0);
            var figure = MakeFigure();
            var isDrawn = Try(width, height);

            if (!isDrawn)
            {
                Assert.False(FindPair(width, height, -0.01m), Describe(width, height));
                continue;
            }

            // Take each side in until the page is refused. Just before that, some pair of steps must fit, and just after it, none.
            // A pair with less than a hundredth of a unit to spare does not count, because rounding decides those.
            var (narrow, low) = (Shrink(width, side => Try(side, height)), Shrink(height, side => Try(width, side)));
            Assert.True(FindPair(narrow + 0.1m, height, 0.01m), Describe(narrow + 0.1m, height));
            Assert.False(FindPair(narrow, height, -0.01m), Describe(narrow, height));
            Assert.True(FindPair(width, low + 0.1m, 0.01m), Describe(width, low + 0.1m));
            Assert.False(FindPair(width, low, -0.01m), Describe(width, low));

            // A larger page also fits.
            Assert.True(Try(narrow + 0.1m, height + (Pick(1, 400) * scale)), Describe(narrow, height));
            Assert.True(Try(width + (Pick(1, 400) * scale), low + 0.1m), Describe(width, low));
            edges++;

            string Describe(decimal pageWidth, decimal pageHeight)
            {
                return string.Create(
                    CultureInfo.InvariantCulture, $"Case {i}: x {x}, y {y}, page {pageWidth} by {pageHeight}, lines {line} high, titles {title} {xTitle} {yTitle}.");
            }

            PreparedFigure MakeFigure()
            {
                var panel = Plots.Points([x.Start, x.End], [y.Start, y.End]).WithoutMargins();
                panel = xTitle ? panel.WithX(Axis.Linear().WithTitle("T").WithMargin(0)) : panel;
                var single = Figure.Single(yTitle ? panel.WithY(Axis.Linear().WithTitle("T").WithMargin(0)) : panel);
                return (title ? single.WithTitle("T") : single).Prepare();
            }

            bool Try(decimal pageWidth, decimal pageHeight)
            {
                var page = new SizeD((double)pageWidth, (double)pageHeight);
                var layout = FigureLayout.Create(figure, page, text, out _);
                if (layout is not null)
                {
                    CheckLabels(layout, page);
                }

                return layout is not null;
            }

            // Tries every step for each axis. The slack is added to the room for each axis.
            bool FindPair(decimal pageWidth, decimal pageHeight, decimal slack)
            {
                var strip = line + 4;
                var top = 8 + (title ? strip : 0);
                var bottom = pageHeight - 8 - (xTitle ? strip : 0) - line;
                var rows = ListLabels(y).Where(labels => FitsInside(
                    [.. labels.Select(label => (1 - label.Share, line / 2))], line, top, top, bottom + slack, 9));
                var left = 8 + (yTitle ? strip : 0);
                return rows.Select(labels => labels.Max(label => label.Length)).Distinct().ToArray().Any(longest =>
                    ListLabels(x).Any(labels =>
                    {
                        (decimal Share, decimal Half)[] halves = [.. labels.Select(label => (label.Share, label.Length * (decimal)text.Measure("0") / 2))];
                        var needed = halves.Skip(1).Zip(halves).Max(pair => pair.First.Half + pair.Second.Half) + (line / 2);
                        return FitsInside(halves, needed, left, left + (longest * (decimal)text.Measure("0")) + 9, pageWidth - 8 + slack, 0);
                    }));
            }
        }

        Assert.True(edges > 350, $"Only {edges} pages had room.");

        // Finds a length that is refused although 0.1 more is not.
        static decimal Shrink(decimal largest, Func<decimal, bool> fits)
        {
            var refused = 0m;
            while (largest - refused > 0.1m)
            {
                var middle = (largest + refused) / 2;
                (refused, largest) = fits(middle) ? (refused, middle) : (middle, largest);
            }

            return refused;
        }

        int Pick(int first, int end)
        {
            return first + (int)(random.NextDouble() * (end - first));
        }

        (decimal Start, decimal End) PickLimits()
        {
            // Some of the numbers are long, as a year or a count can be.
            var start = Pick(0, 3) switch
            {
                0 => Pick(-200, 200) / 10m,
                1 => 100_000 + Pick(0, 50),
                _ => Pick(-100, 100) * 0.375m,
            };
            return (start, start + (Pick(1, 1500) / (Pick(0, 2) == 0 ? 100m : 10m)));
        }
    }

    /// <summary>Lists the labels that each step gives, as a share of the axis and a number of characters.</summary>
    private static IEnumerable<(decimal Share, int Length)[]> ListLabels((decimal Start, decimal End) limits)
    {
        var width = limits.End - limits.Start;
        foreach (var power in new[] { 0.001m, 0.01m, 0.1m, 1, 10, 100, 1000 })
        {
            foreach (var digits in new[] { 1, 2, 2.5m, 5 })
            {
                var step = digits * power;
                if (width / step is > 40 or < 1)
                {
                    continue;
                }

                // A step such as 0.250 has three decimals here, and its labels have two.
                var decimals = step.ToString("0.#####", CultureInfo.InvariantCulture).Split('.') is [_, var fraction] ? fraction.Length : 0;
                var first = Math.Ceiling(limits.Start / step);
                var values = Enumerable.Range(0, 42).Select(i => (first + i) * step).Where(value => value <= limits.End).ToArray();
                if (values.Length >= 2)
                {
                    yield return [.. values.Select(value => (
                        (value - limits.Start) / width,
                        (value == 0 ? 0 : value).ToString($"F{decimals}", CultureInfo.InvariantCulture).Length))];
                }
            }
        }
    }

    /// <summary>
    /// Says whether an axis of any length has room for its labels. It tries many lengths and, for each, the places where the axis
    /// could start.
    /// </summary>
    private static bool FitsInside(
        (decimal Share, decimal Half)[] labels, decimal apart, decimal first, decimal start, decimal end, decimal after)
    {
        // The labels are the same distance apart, in either order.
        var shortest = Math.Max(1, apart / Math.Abs(labels[1].Share - labels[0].Share));
        var longest = end - after - start;
        for (var i = 0; i <= 20; i++)
        {
            var length = shortest + ((longest - shortest) * i / 20);
            var from = labels.Max(label => first + label.Half - (label.Share * length));
            var to = labels.Min(label => end - label.Half - (label.Share * length));
            if (longest >= shortest && Math.Max(from, start) <= Math.Min(to, end - after - length))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Checks that every label is on the page and that no two of them overlap each other or the plot area.</summary>
    private static void CheckLabels(PlotLayout layout, SizeD page)
    {
        var boxes = layout.Labels.Select(label => label.Box).Append(layout.Panels[0].PlotArea).ToArray();
        for (var i = 0; i < boxes.Length; i++)
        {
            var box = boxes[i];
            Assert.True(box.X > 7.999 && box.Y > 7.999 && box.Right < page.Width - 7.999 && box.Bottom < page.Height - 7.999);
            for (var j = 0; j < i; j++)
            {
                var (x, y) = (
                    Math.Min(box.Right, boxes[j].Right) - Math.Max(box.X, boxes[j].X),
                    Math.Min(box.Bottom, boxes[j].Bottom) - Math.Max(box.Y, boxes[j].Y));
                Assert.False(x > 0.001 && y > 0.001, $"Boxes {j} and {i} overlap on a page of {page}.");
            }
        }
    }

    [Fact]
    public void EachIntervalStartsWithFourLinesOfRoomAndThereAreAtMostTen()
    {
        // The margins take 8 above and 9 + 10 + 8 below. A line is 10 high, so 200 units have room for five intervals.
        var figure = Figure.Single(Plots.Points([0, 11], [0, 10]).WithoutMargins());
        Assert.Equal(["0", "2", "4", "6", "8", "10"], Labels(Layout(figure, new(2000, 235)), LabelRole.YTick));
        Assert.Equal(["0.0", "2.5", "5.0", "7.5", "10.0"], Labels(Layout(figure, new(2000, 234)), LabelRole.YTick));

        // Eleven intervals of 1 would fit easily on the other axis.
        Assert.Equal(["0", "2", "4", "6", "8", "10"], Labels(Layout(figure, new(2000, 235)), LabelRole.XTick));
    }

    [Fact]
    public void ALongFirstLabelStaysOnThePage()
    {
        // Half of the label is 30 units. The labels of the other axis, such as "0.5", take only 18 + 9.
        var layout = Layout(Figure.Single(Plots.Points([1000000000, 1000000010], [0, 5]).WithoutMargins()), new(640, 480));

        Assert.Equal(8, layout.Labels.First(label => label.Role == LabelRole.XTick).Box.X, Tolerance);
    }

    [Fact]
    public void EveryFaultIsReportedAtOnce()
    {
        var long70 = new string('t', 70);
        var figure = Figure.Single(
                Plots.Points([0, 10], [0, 5]).WithX(Axis.Linear().WithTitle(long70)).WithY(Axis.Linear().WithTitle("Response")).WithoutMargins())
            .WithTitle(long70);

        var faults = Fail(figure, new(44.5, 60));

        Assert.All(faults, fault => Assert.Equal(PlotDiagnosticCode.NotEnoughSpace, fault.Code));
        Assert.All(faults, fault => Assert.Null(fault.Layer));
        Assert.Equal([null, "x", "y", "x", "y"], faults.Select(fault => fault.Channel));
        Assert.Equal([null, "panel-1", "panel-1", "panel-1", "panel-1"], faults.Select(fault => fault.Panel));

        // A long title is cut, and the room is never negative.
        var shown = new string('t', 64);
        const string end = "Use a larger page or smaller text.";
        Assert.Equal(
            [
                $"The title of the figure, '{shown}...', needs 420 units of width, but the page of 44.5 by 60 leaves 28. {end}",
                $"The title of the x axis of panel 'panel-1', '{shown}...', needs 420 units of width, but the page of 44.5 by 60 leaves 14. {end}",
                $"The title of the y axis of panel 'panel-1', 'Response', needs 48 units of height, but the page of 44.5 by 60 leaves 30. {end}",
                $"The x axis of panel 'panel-1' needs 14 units of width to show 2 tick labels, but the page of 44.5 by 60 leaves 0. {end}",
                $"The y axis of panel 'panel-1' needs 10 units of height to show 2 tick labels, but the page of 44.5 by 60 leaves 0. {end}",
            ],
            faults.Select(fault => fault.Message));
    }

    [Fact]
    public void ALongColumnNameSaysWhereTheTitleComesFrom()
    {
        var name = new string('n', 50);
        var values = Column.FromSeries(new Series<int>([0, 10]).WithName(name));
        var panel = Plots.Points(values, values);

        // The name is 300 units long. The page leaves 200 − 16 − 14 across and 100 − 16 down.
        const string cause = "Use a larger page or smaller text.";
        const string advice =
            " The title is the name of a column. Replace it with Axis.WithTitle, or hide it with an empty title.";
        string[] expected =
        [
            $"The title of the x axis of panel 'panel-1', '{name}', needs 300 units of width, but the page of 200 by 100 leaves 170. {cause}",
            $"The title of the y axis of panel 'panel-1', '{name}', needs 300 units of height, but the page of 200 by 100 leaves 84. {cause}",
        ];
        Assert.Equal([expected[0] + advice, expected[1] + advice], Messages(panel));

        // A title of the caller's own needs no such advice, even when it is the same text.
        var titled = Axis.Linear().WithTitle(name);
        Assert.Equal([expected[0], expected[1] + advice], Messages(panel.WithX(titled)));
        Assert.Equal([expected[0] + advice, expected[1]], Messages(panel.WithY(titled)));

        // The way out that the message gives.
        var empty = Axis.Linear().WithTitle("");
        Assert.NotNull(Layout(Figure.Single(panel.WithX(empty).WithY(empty)), new(200, 100)));

        static string[] Messages(Panel panel)
        {
            return [.. Fail(Figure.Single(panel), new(200, 100)).Select(fault => fault.Message)];
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 1000)]
    [InlineData(1000, 0)]
    [InlineData(double.Epsilon, double.Epsilon)]
    public void APageWithNoRoomIsReported(double width, double height)
    {
        Assert.NotEmpty(Fail(Fit(), new(width, height)));
        Assert.NotEmpty(Fail(Figure.Single(Panel.Create()), new(width, height)));
    }

    [Fact]
    public void AnEmptyPanelStillNeedsAPlotArea()
    {
        // The margins take 8 on each side.
        var figure = Figure.Single(Panel.Create());

        Assert.NotNull(Layout(figure, new(17, 17)));
        Assert.Equal(
            "The x axis of panel 'panel-1' needs 1 unit of width, but the page of 16 by 17 leaves 0. Use a larger page or smaller text.",
            Assert.Single(Fail(figure, new(16, 17))).Message);
    }

    [Fact]
    public void ExtremePagesAndTextGiveAnAnswer()
    {
        var prepared = Fit().Prepare(Token);

        // Drawing adds the width of a pen, so it cannot draw on the largest page of all.
        var largest = FigureLayout.Create(prepared, new(1e300, 1e300), _text, out _, Token);
        Assert.NotNull(largest);

        // The highest value is 22 units from the top, however far away the bottom is.
        Assert.Equal(22, largest.Panels[0].PlotArea.Y);
        Assert.Equal(22, largest.Panels[0].Y!.ToPosition(22));
        Assert.Throws<OverflowException>(() => FigureLayout.Create(prepared, new(double.MaxValue, double.MaxValue), _text, out _, Token));

        // The labels have thousands of digits.
        var huge = Figure.Single(Plots.Points([BigInteger.Pow(10, 5000), BigInteger.Pow(10, 5000) + 1], [0, 1]));
        Assert.Equal("x", Assert.Single(Fail(huge, _page)).Channel);
        Assert.Null(FigureLayout.Create(prepared, _page, new FixedTextMeasurer(1e308, 1e308, 1e308), out var faults, Token));
        Assert.Equal([null, "x", "y", "x", "y"], faults.Select(fault => fault.Channel));
        Assert.All(faults, fault => Assert.InRange(fault.Message.Length, 1, 300));
    }

    [Fact]
    public void NoDataGivesAnEmptyPlotAreaWithNoTicks()
    {
        Panel[] panels = [Panel.Create(), Plots.Line([1, 2], [double.NaN, double.NaN])];
        Assert.All(panels, panel =>
        {
            var layout = Layout(Figure.Single(panel), new(100, 80));
            Assert.Null(layout.Panels[0].X);
            Assert.Null(layout.Panels[0].Y);
            Assert.Empty(layout.Labels);
            AssertEqual(new(8, 8, 84, 64), layout.Panels[0].PlotArea);

            // An axis with limits of its own keeps them.
            var limited = Layout(Figure.Single(panel.WithX(Axis.Linear(_ten))), new(200, 80));
            Assert.Equal(["0.0", "2.5", "5.0", "7.5", "10.0"], Labels(limited, LabelRole.XTick));
            Assert.NotNull(limited.Panels[0].X);
            Assert.Null(limited.Panels[0].Y);
        });
    }

    [Fact]
    public void ABlankTitleTakesNoRoom()
    {
        var figure = Figure.Single(Plots.Points([0, 10], [0, 5]));

        Assert.Equal(
            Layout(figure, _page).Panels[0].PlotArea,
            Layout(figure.WithTitle(" "), _page).Panels[0].PlotArea);
    }

    [Fact]
    public void PointsOnALimitAreDrawnAndPointsOutsideAreNot()
    {
        // The neighbor of 10 has the same position as 10, but it is outside.
        double[] x = [0, -0.001, 5, 10, Math.BitIncrement(10.0), 11, 5, 5, double.MaxValue];
        double[] y = [0, 5, 5, 10, 5, 5, -1, 10.5, double.MinValue];
        var file = Draw(Plots.Points(x, y));

        Assert.Equal([(0, 0), (5, 5), (10, 10)], file.Points.Select(ToData));
    }

    [Fact]
    public void ALineIsCutWhereItLeavesThePlotArea()
    {
        var file = Draw(Plots.Line([5.0, 15, 0, 5, 20], [5.0, 5, 20, 5, 20]));

        // The first part leaves at x = 10. The second runs along x + y = 20, which meets the plot area only in a corner. The third
        // comes back in at y = 10, two thirds of the way from (0, 20) to (5, 5), and leaves through the same corner.
        Assert.Equal(
            [[(5, 5), (10, 5)], [(10, 10), (10, 10)], [(3.3333, 10), (5, 5), (10, 10)]],
            file.Lines.Select(line => line.Select(ToData)));
    }

    [Fact]
    public void ALineThatStaysOutsideIsNotDrawn()
    {
        Assert.Empty(Draw(Plots.Line([-5, -1, -5], [0, 5, 10])).Lines);
        Assert.Empty(Draw(Plots.Line([-5, 20], [11, 11])).Lines);

        // It passes the corner at a distance.
        Assert.Empty(Draw(Plots.Line([9.0, 12], [12.0, 9])).Lines);
    }

    [Fact]
    public void ALineToAValueFarOutsideKeepsItsDirection()
    {
        // The far end is too far away for a double to hold its position. The line rises one unit for each unit across.
        var line = Assert.Single(Draw(Plots.Line([0, double.MaxValue], [0, double.MaxValue])).Lines);
        Assert.Equal([(0, 0), (10, 10)], line.Select(ToData));

        // The plot area is the smallest that a double can describe, in the middle of the widest line.
        var panel = Plots.Line([-double.MaxValue, double.MaxValue], [5, 5])
            .WithX(Axis.Linear(new Range<double>(0, double.Epsilon))).WithY(Axis.Linear(_ten));
        var layout = Layout(Figure.Single(panel), _square);
        var (area, wide) = (layout.Panels[0].PlotArea, Assert.Single(SvgFile.Read(layout.Picture).Lines));
        Assert.Equal([area.X, area.Right], wide.Select(point => point.X), (a, b) => Math.Abs(a - b) < 0.001);
        Assert.All(wide, point => Assert.Equal(area.Y + (area.Height / 2), point.Y, 0.001));
    }

    [Fact]
    public void SortedAndUnsortedPositionsReportTheSameLossEvenWhenTransparent()
    {
        var axis = Axis.Linear(_ten);
        double[][] orders = [[0, double.Epsilon, 10], [10, double.Epsilon, 0], [0, 10, double.Epsilon]];
        foreach (var order in orders)
        {
            var points = Mark.Points(Column.Copy(order), Column.Copy([1, 2, 3]));
            foreach (var scale in new[] { axis, axis.Reverse() })
            {
                var panel = Panel.Create(points.WithOpacity(0)).WithX(scale);
                var layout = FigureLayout.Create(Figure.Single(panel).Prepare(Token), _page, _text, out var faults, Token);
                Assert.NotNull(layout);
                var warning = Assert.Single(faults);
                Assert.Equal((PlotDiagnosticCode.PrecisionLoss, "x"), (warning.Code, warning.Channel));
                Assert.Empty(SvgFile.Read(layout.Picture).Points);
            }
        }
    }

    [Fact]
    public void ARowThatDiffersFromTheOneBeforeIsKeptEvenWhenTheyShareAPoint()
    {
        // The three small values have one position. Equal rows add nothing.
        Assert.Equal(4, Assert.Single(DrawWithWarning(Plots.Line([0, 1e-20, 2e-20, 10], [5, 5, 5, 5])).Lines).Length);
        Assert.Equal(3, Assert.Single(DrawWithWarning(Plots.Line([0, 1e-20, 1e-20, 10], [5, 5, 5, 5])).Lines).Length);
    }

    [Theory]
    [InlineData(0, 11, -1, 1)]
    [InlineData(4, 5, -1, 1)]
    [InlineData(0, 11, 0.99, 1)]
    public void ALongLayerNeedsLittleMoreMemoryThanItsPoints(double left, double right, double low, double high)
    {
        // The second and third limits leave out most rows.
        const int count = 10_000;
        var x = Enumerable.Range(0, count).Select(i => i / 999.9).ToArray();
        var y = x.Select(Math.Sin).ToArray();

        Assert.All([Plots.Points(x, y), Plots.Line(x, y)], panel =>
        {
            var limited = panel.WithX(Axis.Linear(new Range<double>(left, right))).WithY(Axis.Linear(new Range<double>(low, high)));
            var prepared = Figure.Single(limited).Prepare(Token);
            var allocated = AllocationCounter.Allocated(() => FigureLayout.Create(prepared, _square, _text, out _)!);

            // A point is two doubles. Lists that grow can hold it a few times over. Exact arithmetic takes over 1,000 bytes a row.
            Assert.InRange(allocated, 0, 100 * count);
        });
    }

    [Fact]
    public void AMissingValueLeavesAGapAndALoneRowIsADot()
    {
        double[] x = [0, 1, 2, 3, 4, 5, 6, 6, 7];
        double[] y = [1, 2, double.NaN, 3, double.NaN, 5, 6, 6, 7];

        Assert.Equal(
            [[(0, 1), (1, 2)], [(3, 3), (3, 3)], [(5, 5), (6, 6), (7, 7)]],
            Draw(Plots.Line(x, y)).Lines.Select(line => line.Select(ToData)));

        // The same holds when there is no other row. Outside the limits it has no dot.
        Assert.Equal(2, Assert.Single(Draw(Plots.Line([1], [5])).Lines).Length);
        Assert.Empty(Draw(Plots.Line([11], [5])).Lines);
    }

    [Fact]
    public void LayersPaintInOrder()
    {
        var points = Mark.Points(Column.Copy([5]), Column.Copy([5]));
        var line = Mark.Line(Column.Copy([0, 10]), Column.Copy([0, 10]));

        Assert.Equal(["points", "line"], Draw(Panel.Create(points, line)).Layers);
        Assert.Equal(["line", "points", "points"], Draw(Panel.Create(line, points, points)).Layers);

        // The colors start again after the last one.
        var colors = Draw(Panel.Create([.. Enumerable.Repeat(line, 7)])).Colors;
        Assert.Equal(6, colors.Distinct().Count());
        Assert.Equal(colors[0], colors[6]);
    }

    [Fact]
    public void AScaleTakesEveryNumberType()
    {
        var x = Layout(Fit(), _page).Panels[0].X!;

        Assert.Equal(73, x.ToPosition(1), Tolerance);
        Assert.Equal(73, x.ToPosition(1m), Tolerance);
        Assert.Equal(73, x.ToPosition((Half)1), Tolerance);
        Assert.Equal(73, x.ToPosition(new NaFloat<double>(1)), Tolerance);
        Assert.Equal(43, x.ToPosition(-0.0));
        Assert.Equal(343, x.ToPosition(10));

        // A value outside the limits is outside the plot area.
        Assert.Equal(13, x.ToPosition(-1), Tolerance);
        Assert.Equal(373, x.ToPosition(11), Tolerance);
    }

    [Fact]
    public void AScaleRejectsAValueWithNoPosition()
    {
        var x = Layout(Fit(), _page).Panels[0].X!;

        Assert.Throws<ArgumentException>("value", () => x.ToPosition(double.NaN));
        Assert.Throws<ArgumentException>("value", () => x.ToPosition(double.NegativeInfinity));
        Assert.Throws<ArgumentException>("value", () => x.ToPosition(NaInt<int>.Na));
        Assert.Throws<ArgumentException>("value", () => x.ToPosition('a'));
        Assert.Throws<OverflowException>(() => x.ToPosition(double.MaxValue));
    }

    [Fact]
    public void NeighborsOnANarrowAxisHaveTheirOwnPositions()
    {
        const long limit = 1L << 53;
        var layout = Layout(Figure.Single(Plots.Points([limit, limit + 1], [0, 1]).WithoutMargins()), new(640, 480));
        var panel = layout.Panels[0];

        // As doubles, the two values are equal.
        Assert.Equal(panel.PlotArea.X, panel.X!.ToPosition(limit));
        Assert.Equal(panel.PlotArea.Right, panel.X.ToPosition(limit + 1), Tolerance);

        // The drawing keeps them apart too. The file has three decimals.
        var points = SvgFile.Read(layout.Picture).Points;
        Assert.Equal([panel.PlotArea.X, panel.PlotArea.Right], points.Select(point => point.X), (a, b) => Math.Abs(a - b) < 0.001);
    }

    [Fact]
    public void TheEndsOfAnExtremeAxisAreTheEndsOfThePlotArea()
    {
        AssertEnds(-double.MaxValue, double.MaxValue);
        AssertEnds(0, double.Epsilon);
        AssertEnds(1, Math.BitIncrement(1.0));

        static void AssertEnds(double start, double end)
        {
            var panel = Layout(Figure.Single(Plots.Line([0, 1], [start, end]).WithoutMargins()), new(640, 480)).Panels[0];
            Assert.Equal(panel.PlotArea.Bottom, panel.Y!.ToPosition(start));
            Assert.Equal(panel.PlotArea.Y, panel.Y.ToPosition(end), Tolerance);
        }
    }

    [Fact]
    public void ThePublicCallsAgree()
    {
        var prepared = Fit().Prepare(Token);
        var style = new TextStyle(DejaVuSans.Regular, 12);

        var layout = prepared.Layout(new(640, 480), style, CultureInfo.InvariantCulture, Token);
        Assert.True(prepared.TryLayout(new(640, 480), style, out var same, out var diagnostics));

        Assert.Equal(SvgFile.Write(layout.Picture), SvgFile.Write(same.Picture));
        Assert.Equal(new(640, 480), layout.Picture.Size);
        Assert.False(diagnostics.IsDefault);
        Assert.Empty(diagnostics);
        Assert.Equal(diagnostics, layout.Diagnostics);

        Assert.False(prepared.TryLayout(new(20, 20), style, out var none, out diagnostics));
        Assert.Null(none);
        var error = Assert.Throws<PlotException>(() => prepared.Layout(new(20, 20), style, CultureInfo.InvariantCulture, Token));
        Assert.Equal(diagnostics.Select(item => item.Message), error.Diagnostics.Select(item => item.Message));

        Assert.Throws<ArgumentNullException>("style", () => prepared.Layout(new(640, 480), null!, CultureInfo.InvariantCulture, Token));
        Assert.Throws<ArgumentNullException>("style", () => prepared.TryLayout(new(640, 480), null!, out _, out _));
    }

    [Fact]
    public void LargerTextGetsMoreRoom()
    {
        var prepared = Fit().Prepare(Token);
        var small = prepared.Layout(new(640, 480), new(DejaVuSans.Regular, 10), CultureInfo.InvariantCulture, Token).Panels[0].PlotArea;
        var large = prepared.Layout(new(640, 480), new(DejaVuSans.Regular, 20), CultureInfo.InvariantCulture, Token).Panels[0].PlotArea;

        // DejaVu Sans has 1901 units above and 483 below the baseline in a 2048-unit em.
        const double height = (1901 + 483) / 2048.0;
        Assert.Equal(12 + (10 * height), small.Y, Tolerance);
        Assert.Equal(12 + (20 * height), large.Y, Tolerance);
        Assert.True(large.X > small.X && large.Right < small.Right && large.Bottom < small.Bottom);
    }

    private static readonly SizeD _square = SquarePage();

    /// <summary>The page on which 0 to 10 takes 1000 units each way, so that a position rounded to 0.001 is a value to 0.00001.</summary>
    private static SizeD SquarePage()
    {
        // As for the page above, with no titles: 8 + 12 + 9 and 6 + 8 across, and 8 + 5 and 9 + 10 + 8 down.
        return new(1043, 1040);
    }

    private static (double X, double Y) ToData(PointD point)
    {
        return (Math.Round((point.X - 29) / 100, 4), Math.Round((1013 - point.Y) / 100, 4));
    }

    private static SvgFile DrawWithWarning(Panel panel)
    {
        var figure = Figure.Single(panel.WithX(Axis.Linear(_ten)).WithY(Axis.Linear(_ten)));
        var layout = FigureLayout.Create(figure.Prepare(), _square, _text, out var warnings);
        Assert.NotNull(layout);
        Assert.Equal(PlotDiagnosticCode.PrecisionLoss, Assert.Single(warnings).Code);
        Assert.Equal("x", warnings[0].Channel);
        return SvgFile.Read(layout.Picture);
    }

    private static SvgFile Draw(Panel panel)
    {
        var layout = Layout(Figure.Single(panel.WithX(Axis.Linear(_ten)).WithY(Axis.Linear(_ten))), _square);
        AssertEqual(new(29, 13, 1000, 1000), layout.Panels[0].PlotArea);
        return SvgFile.Read(layout.Picture);
    }

    private static Figure Fit()
    {
        // The true answers. The fit itself rounds them.
        var fit = LinearRegression.Fit<int, double>([0, 1, 10], [10, -7, 22]) with { Slope = 2, Intercept = 1 };
        return Figure.Single(
                Plots.Points([0, 1, 10], [10.0, -7.0, 22.0])
                    .Add(Mark.FittedLine(fit, _ten))
                    .WithX(Axis.Linear(_ten).WithTitle("Dose"))
                    .WithY(Axis.Linear().WithTitle("Response").WithMargin(0)))
            .WithTitle("Response by dose");
    }

    private static PlotLayout Layout(Figure figure, SizeD size)
    {
        var layout = FigureLayout.Create(figure.Prepare(), size, _text, out var faults);
        Assert.Empty(faults.Select(fault => fault.Message));
        return layout!;
    }

    private static ImmutableArray<PlotDiagnostic> Fail(Figure figure, SizeD size)
    {
        Assert.Null(FigureLayout.Create(figure.Prepare(), size, _text, out var faults));
        return faults;
    }

    private static IEnumerable<string> Labels(PlotLayout layout, LabelRole role)
    {
        return layout.Labels.Where(label => label.Role == role).Select(label => label.Text);
    }

    private static void AssertLabel(PlotLayout layout, string text, RectD box, PointD baseline)
    {
        var label = Assert.Single(layout.Labels, label => label.Text == text);
        AssertEqual(box, label.Box);
        Assert.Equal(baseline.X, label.Baseline.X, Tolerance);
        Assert.Equal(baseline.Y, label.Baseline.Y, Tolerance);
    }

    private static void AssertEqual(RectD expected, RectD actual)
    {
        Assert.Equal(expected.X, actual.X, Tolerance);
        Assert.Equal(expected.Y, actual.Y, Tolerance);
        Assert.Equal(expected.Width, actual.Width, Tolerance);
        Assert.Equal(expected.Height, actual.Height, Tolerance);
    }

    /// <summary>Lists the names of the parts in the order that they start, and each text with the innermost part that holds it.</summary>
    private sealed class NameSink : PictureSink
    {
        private readonly Stack<string> _open = [];

        public List<string> Names { get; } = [];

        public List<(string? Part, string Text)> Texts { get; } = [];

        public override void FillPath(Path2D path, Rgba32 color)
        {
        }

        public override void DrawPath(Path2D path, Pen pen)
        {
        }

        public override void DrawSymbols(Path2D symbol, ReadOnlySpan<PointD> positions, Rgba32? fill, Pen? outline)
        {
        }

        public override bool BeginPicture(Picture picture, Affine2D transform, RectD? clip) => true;

        public override void EndPicture()
        {
        }

        public override bool BeginText(string text, Picture outlines, PointD baseline)
        {
            Texts.Add((_open.TryPeek(out var part) ? part : null, text));
            return base.BeginText(text, outlines, baseline);
        }

        public override void BeginPart(string name)
        {
            Names.Add(name);
            _open.Push(name);
        }

        public override void EndPart() => _open.Pop();
    }
}
