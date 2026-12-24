// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using Axiotypic.Drawing;
using Axiotypic.Numerics;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

public class PlotLayoutTests
{
    // A position is a few hundred units and takes a handful of roundings, each off by less than 1e-13.
    private const double Tolerance = 1e-11;

    private static readonly FixedTextMeasurer _text = new();
    private static readonly Range<int> _ten = new(0, 10);

    /// <summary>
    /// The page is as large as a plot area of 300 by 200 needs. Beside it are a margin of 8, a title of 10 + 4, two digits of
    /// 6 and a gap and a tick of 4 + 5, which makes 43. On the right are half of "10" and a margin, 6 + 8. Above it are the
    /// margin, a title and half a label, 8 + 14 + 5. Below it are a tick and a gap, a label, a title and the margin, 9 + 10 + 14 + 8.
    /// </summary>
    private static readonly SizeD _page = new(357, 268);

    [Fact]
    public void ThePointAtOneSitsThirtyUnitsIntoAPlotAreaOfThreeHundred()
    {
        var layout = Layout(Fit(), _page);

        var panel = Assert.Single(layout.Panels);
        Assert.Equal("panel-1", panel.Key);
        AssertEqual(new(43, 27, 300, 200), panel.PlotArea);
        Assert.Equal(30, panel.X!.ToPosition(1) - panel.PlotArea.X, Tolerance);

        // The first observation is at 10, which is 17 of 29 units above the lowest value.
        Assert.Equal(227 - (200 * 17 / 29.0), panel.Y!.ToPosition(10.0), Tolerance);

        // The drawing agrees with the transforms.
        var points = SvgFile.Read(layout.Picture).Points;
        Assert.Equal([43, 73, 343], points.Select(point => point.X));
        Assert.Equal([109.759, 227, 27], points.Select(point => point.Y));
    }

    [Fact]
    public void TheWholePageMatchesItsExpectedFile()
    {
        // This also checks that the bytes are the same on every platform that runs the tests. The line starts at (0, 1) and
        // ends at (10, 21), so it goes from 227 − 200 × 8 / 29 to 227 − 200 × 28 / 29.
        const string expected = """
            <?xml version="1.0" encoding="utf-8"?>
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="357" height="268" viewBox="0 0 357 268">
              <defs>
                <path id="symbol1" d="M3 0C3 0.796 2.684 1.559 2.121 2.121C1.559 2.684 0.796 3 0 3C-0.796 3 -1.559 2.684 -2.121 2.121C-2.684 1.559 -3 0.796 -3 0C-3 -0.796 -2.684 -1.559 -2.121 -2.121C-1.559 -2.684 -0.796 -3 0 -3C0.796 -3 1.559 -2.684 2.121 -2.121C2.684 -1.559 3 -0.796 3 0Z" />
              </defs>
              <path d="M0 0L357 0L357 268L0 268Z" fill="#ffffff" />
              <path d="M43 27L43 227L343 227M43 227L43 232M103 227L103 232M163 227L163 232M223 227L223 232M283 227L283 232M343 227L343 232M43 178.724L38 178.724M43 109.759L38 109.759M43 40.793L38 40.793" fill="none" stroke="#000000" stroke-width="1" />
              <g fill="#0072b2">
                <use xlink:href="#symbol1" x="43" y="109.759" />
                <use xlink:href="#symbol1" x="73" y="227" />
                <use xlink:href="#symbol1" x="343" y="27" />
              </g>
              <path d="M43 171.828L343 33.897" fill="none" stroke="#d55e00" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" />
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

        // Each title is centered on the plot area, whose center is (193, 127).
        AssertLabel(layout, "Response by dose", new(193 - 48, 8, 96, 10), new(145, 16));
        AssertLabel(layout, "Dose", new(193 - 12, 250, 24, 10), new(181, 258));

        // This one reads upward, so its baseline starts at the bottom.
        AssertLabel(layout, "Response", new(8, 127 - 24, 10, 48), new(16, 151));

        // The tick at 2 is a fifth of the way along. The one at 20 is 27 of 29 units up.
        AssertLabel(layout, "2", new(103 - 3, 236, 6, 10), new(100, 244));
        AssertLabel(layout, "20", new(43 - 9 - 12, 227 - (200 * 27 / 29.0) - 5, 12, 10), new(22, 227 - (200 * 27 / 29.0) + 3));
    }

    [Fact]
    public void LabelsNeverOverlapOrLeaveThePageAtAnySize()
    {
        Figure[] figures =
        [
            Fit(),
            Figure.Single(Plot.Line([0.001, 0.002], [-123456.0, 5])),
            Figure.Single(Plot.Points([1L << 53, (1L << 53) + 1], [double.MaxValue, -double.MaxValue]).WithY(Axis.Linear().WithTitle("Wide"))),
            Figure.Single(Plot.Points([1000000000, 1000000010], [0, 5])),
            Figure.Single(Plot.Points([-0.5m, 99.5m], [double.Epsilon, 3 * double.Epsilon])).WithTitle("Small"),
        ];
        TextMeasurer[] measurers = [_text, new FixedTextMeasurer(12, 40, 10), new FixedTextMeasurer(0.7, 1, 0.3)];
        var fitted = 0;
        foreach (var figure in figures)
        {
            var prepared = figure.Prepare();
            foreach (var text in measurers)
            {
                for (var width = 5; width <= 1200; width = (width * 3 / 2) + 1)
                {
                    for (var height = 5; height <= 900; height = (height * 3 / 2) + 1)
                    {
                        if (FigureLayout.Create(prepared, new(width, height), text, out var faults) is not { } layout)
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

        static void CheckLabels(PlotLayout layout, SizeD page)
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
            return Figure.Single(Plot.Points([0, 10], [0, 5]));
        }
    }

    [Fact]
    public void ANarrowPageTakesMoreTicksWhenTheirLabelsAreShorter()
    {
        // The largest step with two ticks is 2.5. Its labels of 3 characters need 23 units for each 2.5 of the 8.5. The labels of
        // a step of 2 need 11 for each 2, which comes to 46.75. The margins take 8 + 6 + 9 and 8, and the tick at 8 is far enough
        // from the end for its label.
        var figure = Figure.Single(Plot.Points([0.5, 9.0], [0, 5]));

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
            expected, string.Join(' ', Labels(Layout(Figure.Single(Plot.Points(x, [0, 5])), new(width, 300)), LabelRole.XTick)));
    }

    [Fact]
    public void ANarrowPageIsRefusedOnlyWhenNoStepFits()
    {
        // Limits like these give labels of many lengths. What each step needs is found with decimals, apart from the code under
        // test.
        var random = new Philox(126);
        var (fitted, refused) = (0, 0);
        for (var i = 0; i < 1500; i++)
        {
            var start = Pick(-200, 200) / 10m;
            var end = start + (Pick(1, 1500) / 100m);
            var width = Pick(45, 160);
            var isDrawn = FigureLayout.Create(
                Figure.Single(Plot.Points([start, end], [0, 5])).Prepare(), new(width, 300), _text, out _) is not null;
            decimal[] steps = [0.001m, 0.002m, 0.0025m, 0.005m, 0.01m, 0.02m, 0.025m, 0.05m, 0.1m, 0.2m, 0.25m, 0.5m, 1, 2, 2.5m, 5, 10];

            var spare = steps.Max(step => FindSpare(start, end, step, width));
            if (Math.Abs(spare) < 0.000001m)
            {
                // It fits exactly, so rounding decides.
                continue;
            }

            Assert.True(
                spare > 0 == isDrawn,
                string.Create(CultureInfo.InvariantCulture, $"A page {width} wide for {start} to {end} is drawn: {isDrawn}."));
            _ = isDrawn ? fitted++ : refused++;
        }

        Assert.True(fitted > 300 && refused > 300, $"{fitted} pages had room and {refused} had none.");

        int Pick(int first, int end)
        {
            return first + (int)(random.NextDouble() * (end - first));
        }

        // Says how much more room the labels have than they need. The plot area starts after the strip of 23, or after a margin of
        // 8 and half of the first label.
        static decimal FindSpare(decimal start, decimal end, decimal step, int page)
        {
            var values = Enumerable.Range(0, 31).Select(i => (Math.Ceiling(start / step) + i) * step).TakeWhile(value => value <= end).ToArray();
            if (values.Length is < 2 or > 30)
            {
                // A label needs at least 11 units, so 30 of them never fit on 160.
                return decimal.MinValue;
            }

            var format = step.ToString(CultureInfo.InvariantCulture).Split('.') is [_, var decimals] ? $"F{decimals.Length}" : "F0";
            var halves = values.Select(value => (value == 0 ? 0 : value).ToString(format, CultureInfo.InvariantCulture).Length * 3m).ToArray();
            var room = page - 8 - Math.Max(23, 8 + halves[0]);
            var width = values.Zip(halves).Where(tick => tick.First > start)
                .Min(tick => (room - tick.Second) * (end - start) / (tick.First - start));
            width = Math.Min(width, room);
            return halves.Skip(1).Zip(halves).Min(pair => (step / (end - start) * width) - pair.First - pair.Second - 5);
        }
    }

    [Fact]
    public void EachIntervalStartsWithFourLinesOfRoomAndThereAreAtMostTen()
    {
        // The margins take 8 + 5 above and 9 + 10 + 8 below. A line is 10 high, so 200 units have room for five intervals.
        var figure = Figure.Single(Plot.Points([0, 11], [0, 10]));
        Assert.Equal(["0", "2", "4", "6", "8", "10"], Labels(Layout(figure, new(2000, 240)), LabelRole.YTick));
        Assert.Equal(["0.0", "2.5", "5.0", "7.5", "10.0"], Labels(Layout(figure, new(2000, 239)), LabelRole.YTick));

        // Eleven intervals of 1 would fit easily on the other axis.
        Assert.Equal(["0", "2", "4", "6", "8", "10"], Labels(Layout(figure, new(2000, 240)), LabelRole.XTick));
    }

    [Fact]
    public void ALongFirstLabelStaysOnThePage()
    {
        // Half of the label is 30 units. The labels of the other axis, such as "0.5", take only 18 + 9.
        var layout = Layout(Figure.Single(Plot.Points([1000000000, 1000000010], [0, 5])), new(640, 480));

        Assert.Equal(8, layout.Labels.First(label => label.Role == LabelRole.XTick).Box.X, Tolerance);
    }

    [Fact]
    public void EveryFaultIsReportedAtOnce()
    {
        var long70 = new string('t', 70);
        var figure = Figure.Single(
                Plot.Points([0, 10], [0, 5]).WithX(Axis.Linear().WithTitle(long70)).WithY(Axis.Linear().WithTitle("Response")))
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
                $"The title of the figure, '{shown}…', needs 420 units of width, but the page of 44.5 by 60 leaves 28. {end}",
                $"The title of the x axis of panel 'panel-1', '{shown}…', needs 420 units of width, but the page of 44.5 by 60 leaves 14. {end}",
                $"The title of the y axis of panel 'panel-1', 'Response', needs 48 units of height, but the page of 44.5 by 60 leaves 30. {end}",
                $"The x axis of panel 'panel-1' needs 14 units of width to show 2 tick labels, but the page of 44.5 by 60 leaves 0. {end}",
                $"The y axis of panel 'panel-1' needs 10 units of height to show 2 tick labels, but the page of 44.5 by 60 leaves 0. {end}",
            ],
            faults.Select(fault => fault.Message));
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
        var prepared = Fit().Prepare();

        // Drawing adds the width of a pen, so it cannot draw on the largest page of all.
        Assert.NotNull(FigureLayout.Create(prepared, new(1e300, 1e300), _text, out _));
        Assert.Throws<OverflowException>(() => FigureLayout.Create(prepared, new(double.MaxValue, double.MaxValue), _text, out _));

        // Its labels have thousands of digits.
        var huge = Figure.Single(Plot.Points([BigInteger.Pow(10, 5000), BigInteger.Pow(10, 5000) + 1], [0, 1]));
        Assert.Equal("x", Assert.Single(Fail(huge, _page)).Channel);
        Assert.Null(FigureLayout.Create(prepared, _page, new FixedTextMeasurer(1e308, 1e308, 1e308), out var faults));
        Assert.Equal([null, "x", "y", "x", "y"], faults.Select(fault => fault.Channel));
        Assert.All(faults, fault => Assert.InRange(fault.Message.Length, 1, 300));
    }

    [Fact]
    public void NoDataGivesAnEmptyPlotAreaWithNoTicks()
    {
        Panel[] panels = [Panel.Create(), Plot.Line([1, 2], [double.NaN, double.NaN])];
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
        var figure = Figure.Single(Plot.Points([0, 10], [0, 5]));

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
        var file = Draw(Plot.Points(x, y));

        Assert.Equal([(0, 0), (5, 5), (10, 10)], file.Points.Select(ToData));
    }

    [Fact]
    public void ALineIsCutWhereItLeavesThePlotArea()
    {
        var file = Draw(Plot.Line([5.0, 15, 0, 5, 20], [5.0, 5, 20, 5, 20]));

        // The first part leaves at x = 10. The second runs along x + y = 20, which meets the plot area only in a corner. The third
        // comes back in at y = 10, two thirds of the way from (0, 20) to (5, 5), and leaves through the same corner.
        Assert.Equal(
            [[(5, 5), (10, 5)], [(10, 10), (10, 10)], [(3.3333, 10), (5, 5), (10, 10)]],
            file.Lines.Select(line => line.Select(ToData)));
    }

    [Fact]
    public void ALineThatStaysOutsideIsNotDrawn()
    {
        Assert.Empty(Draw(Plot.Line([-5, -1, -5], [0, 5, 10])).Lines);
        Assert.Empty(Draw(Plot.Line([-5, 20], [11, 11])).Lines);

        // It passes the corner at a distance.
        Assert.Empty(Draw(Plot.Line([9.0, 12], [12.0, 9])).Lines);
    }

    [Fact]
    public void ALineToAValueFarOutsideKeepsItsDirection()
    {
        // The far end is too far away for a double to hold its position. The line rises one unit for each unit across.
        var line = Assert.Single(Draw(Plot.Line([0, double.MaxValue], [0, double.MaxValue])).Lines);
        Assert.Equal([(0, 0), (10, 10)], line.Select(ToData));

        // The plot area is the smallest that a double can describe, in the middle of the widest line.
        var panel = Plot.Line([-double.MaxValue, double.MaxValue], [5, 5])
            .WithX(Axis.Linear(new Range<double>(0, double.Epsilon))).WithY(Axis.Linear(_ten));
        var layout = Layout(Figure.Single(panel), _square);
        var (area, wide) = (layout.Panels[0].PlotArea, Assert.Single(SvgFile.Read(layout.Picture).Lines));
        Assert.Equal([area.X, area.Right], wide.Select(point => point.X), (a, b) => Math.Abs(a - b) < 0.001);
        Assert.All(wide, point => Assert.Equal(area.Y + (area.Height / 2), point.Y, 0.001));
    }

    [Fact]
    public void AMissingValueLeavesAGapAndALoneRowIsADot()
    {
        double[] x = [0, 1, 2, 3, 4, 5, 6, 6, 7];
        double[] y = [1, 2, double.NaN, 3, double.NaN, 5, 6, 6, 7];

        Assert.Equal(
            [[(0, 1), (1, 2)], [(3, 3), (3, 3)], [(5, 5), (6, 6), (7, 7)]],
            Draw(Plot.Line(x, y)).Lines.Select(line => line.Select(ToData)));

        // A lone row outside the limits has no dot.
        Assert.Empty(Draw(Plot.Line([11], [5])).Lines);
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
        var layout = Layout(Figure.Single(Plot.Points([limit, limit + 1], [0, 1])), new(640, 480));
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
            var panel = Layout(Figure.Single(Plot.Line([0, 1], [start, end])), new(640, 480)).Panels[0];
            Assert.Equal(panel.PlotArea.Bottom, panel.Y!.ToPosition(start));
            Assert.Equal(panel.PlotArea.Y, panel.Y.ToPosition(end), Tolerance);
        }
    }

    [Fact]
    public void ThePublicCallsAgree()
    {
        var prepared = Fit().Prepare();
        var style = new TextStyle(DejaVuSans.Regular, 12);

        var layout = prepared.Layout(new(640, 480), style);
        Assert.True(prepared.TryLayout(new(640, 480), style, out var same, out var diagnostics));

        Assert.Equal(SvgFile.Write(layout.Picture), SvgFile.Write(same.Picture));
        Assert.Equal(new(640, 480), layout.Picture.Size);
        Assert.False(diagnostics.IsDefault);
        Assert.Empty(diagnostics);
        Assert.Equal(diagnostics, layout.Diagnostics);

        Assert.False(prepared.TryLayout(new(20, 20), style, out var none, out diagnostics));
        Assert.Null(none);
        var error = Assert.Throws<PlotException>(() => prepared.Layout(new(20, 20), style));
        Assert.Equal(diagnostics.Select(item => item.Message), error.Diagnostics.Select(item => item.Message));

        Assert.Throws<ArgumentNullException>("style", () => prepared.Layout(new(640, 480), null!));
        Assert.Throws<ArgumentNullException>("style", () => prepared.TryLayout(new(640, 480), null!, out _, out _));
    }

    [Fact]
    public void LargerTextGetsMoreRoom()
    {
        var prepared = Fit().Prepare();
        var small = prepared.Layout(new(640, 480), new(DejaVuSans.Regular, 10)).Panels[0].PlotArea;
        var large = prepared.Layout(new(640, 480), new(DejaVuSans.Regular, 20)).Panels[0].PlotArea;

        // DejaVu Sans has a line of 1901 + 483 units, of 2048 to the em. At a size of 10 that is 11.640625. The strip for the
        // figure's title and half a label are 8 + 15.640625 + 5.8203125.
        Assert.Equal(29.4609375, small.Y, Tolerance);
        Assert.Equal(46.921875, large.Y, Tolerance);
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
                Plot.Points([0, 1, 10], [10.0, -7.0, 22.0])
                    .Add(Mark.FittedLine(fit, _ten))
                    .WithX(Axis.Linear(_ten).WithTitle("Dose"))
                    .WithY(Axis.Linear().WithTitle("Response")))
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
}
