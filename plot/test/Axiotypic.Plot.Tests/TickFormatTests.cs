// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Axiotypic.Drawing;
using Axiotypic.Plot.Raster;

namespace Axiotypic.Plot.Tests;

public class TickFormatTests
{
    private static readonly SizeD _size = new(640, 480);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AShareReadsAsAPercentageAndTheTableKeepsIt()
    {
        var axis = Axis.Linear().WithTicks([0.25, 0.5]).WithTickFormat(TickFormat.Percent(0));
        var figure = Figure.Single(Plots.Points([0.25, 0.5], [1, 2]).WithX(axis));

        // The culture has no space before the sign.
        var tight = Culture(format => format.PercentPositivePattern = 1);
        Assert.Equal(["25%", "50%"], Labels(Layout(figure, tight)));
        Assert.Equal(["25 %", "50 %"], Labels(Layout(figure, CultureInfo.InvariantCulture)));

        var prepared = figure.Prepare(Token);
        Assert.Contains("x (Double): 0.25, 0.5", TableEmitter.Write(prepared), StringComparison.Ordinal);
        Assert.Equal(Figure.Single(Plots.Points([0.25, 0.5], [1, 2])).Prepare(Token).Summary, prepared.Summary);
    }

    [Fact]
    public void TheLayoutCultureSetsTheSeparatorsAndSvgCoordinatesStayInvariant()
    {
        var comma = Culture(format =>
        {
            format.NumberDecimalSeparator = ",";
            format.PercentDecimalSeparator = ";";
            format.NegativeSign = "−";
        });
        var axis = Axis.Linear(new Range<double>(-1, 1)).WithTicks([-0.5, 0, 0.625]);
        var number = Draw(axis.WithTickFormat(TickFormat.Fixed(3)));
        var percent = Draw(axis.WithTickFormat(TickFormat.Percent(1)));
        Assert.Equal(["-0.500", "0.000", "0.625"], Labels(Layout(number, CultureInfo.InvariantCulture)));
        Assert.Equal(["−0,500", "0,000", "0,625"], Labels(Layout(number, comma)));
        Assert.Equal(["-50.0 %", "0.0 %", "62.5 %"], Labels(Layout(percent, CultureInfo.InvariantCulture)));
        Assert.Equal(["−50;0 %", "0;0 %", "62;5 %"], Labels(Layout(percent, comma)));

        var paths = Regex.Matches(SvgFile.Write(Layout(number, comma).Picture), " d=\"([^\"]*)\"");
        Assert.NotEmpty(paths);
        Assert.All(paths, path => Assert.Matches("^[-0-9. MLQCZ]+$", path.Groups[1].Value));
    }

    [Fact]
    public void EveryPercentPatternAgreesWithDotNet()
    {
        // .NET writes these two values without rounding, so it is an independent reference.
        ExactNumber[] values = [ExactNumber.FromDecimal(-0.125m), ExactNumber.FromDecimal(0.125m)];
        for (var pattern = 0; pattern <= 11; pattern++)
        {
            var culture = Culture(format =>
            {
                format.PercentNegativePattern = pattern;
                format.PercentPositivePattern = pattern % 4;
            });
            Assert.Equal(
                [(-0.125m).ToString("P1", culture), 0.125m.ToString("P1", culture)], TickFormat.Percent(1).Write(values, culture));
        }
    }

    [Theory]
    [InlineData("0.145", 2, "0.15")]
    [InlineData("-0.145", 2, "-0.15")]
    [InlineData("2.5", 0, "3")]
    [InlineData("-0.004", 2, "0.00")]
    [InlineData("9.999", 2, "10.00")]
    [InlineData("1234567", 0, "1234567")]
    [InlineData("9007199254740993", 1, "9007199254740993.0")]
    [InlineData("1.23E+3", 0, "1230")]
    [InlineData("5e-3", 3, "0.005")]
    public void HalvesRoundAwayFromZeroAndZeroHasNoSign(string value, int decimals, string expected)
    {
        Assert.Equal([expected], TickFormat.Fixed(decimals).Write([ExactNumber.FromText(value)], CultureInfo.InvariantCulture));
    }

    [Fact]
    public void AChosenTickRoundsTheNumberThatAReaderWouldSee()
    {
        // The double nearest 0.145 is a little less, but the axis shows it as 0.145.
        Assert.True(ExactNumber.FromDouble(0.145).CompareTo(ExactNumber.FromDecimal(0.145m)) < 0);
        var axis = Axis.Linear(new Range<int>(0, 1)).WithTickFormat(TickFormat.Percent(0));
        Assert.Equal(["15 %"], Labels(Layout(Draw(axis.WithTicks([0.145])), CultureInfo.InvariantCulture)));
        Assert.Equal(["15 %"], Labels(Layout(Draw(axis.WithTicks([0.145f])), CultureInfo.InvariantCulture)));
        Assert.Equal(["15 %"], Labels(Layout(Draw(axis.WithTicks([0.145m])), CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void ChosenTicksThatReadAlikeAreAnError()
    {
        var axis = Axis.Linear(new Range<int>(0, 1)).WithTickFormat(TickFormat.Percent(0));
        foreach (var vertical in new[] { false, true })
        {
            var problem = Assert.Single(Faults(axis.WithTicks([0.121, 0.124]), vertical));
            Assert.Equal((PlotDiagnosticCode.InvalidData, "panel-1", vertical ? "y" : "x"), (problem.Code, problem.Panel, problem.Channel));
            Assert.Contains("'12 %'", problem.Message, StringComparison.Ordinal);
        }

        // Another decimal place separates them, on an axis with room for both. A tick outside the limits cannot repeat a label.
        Assert.Equal(
            ["12.1 %", "12.4 %"],
            Labels(Layout(
                Draw(Axis.Linear(new Range<double>(0.12, 0.125)).WithTicks([0.121, 0.124]).WithTickFormat(TickFormat.Percent(1))),
                CultureInfo.InvariantCulture)));
        var limited = Axis.Linear(new Range<double>(0.122, 1)).WithTickFormat(TickFormat.Percent(0)).WithTicks([0.121, 0.124]);
        Assert.Equal(["12 %"], Labels(Layout(Draw(limited), CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void AutomaticTicksMoveToPlacesThatNeedNoRounding()
    {
        // On this page the steps are 0.25 without a format. One decimal place cannot write 0.25.
        SizeD low = new(640, 200);
        var axis = Axis.Linear(new Range<int>(0, 1));
        Assert.Equal(["0.00", "0.25", "0.50", "0.75", "1.00"], Labels(Layout(Draw(axis, vertical: true), CultureInfo.InvariantCulture, low), LabelRole.YTick));
        var steps = Labels(
            Layout(Draw(axis.WithTickFormat(TickFormat.Fixed(1)), vertical: true), CultureInfo.InvariantCulture, low), LabelRole.YTick);
        Assert.Equal(["0.0", "0.5", "1.0"], steps);

        // Percentages can write each quarter.
        Assert.Equal(
            ["0 %", "25 %", "50 %", "75 %", "100 %"],
            Labels(Layout(Draw(axis.WithTickFormat(TickFormat.Percent(0)), vertical: true), CultureInfo.InvariantCulture, low), LabelRole.YTick));
    }

    [Fact]
    public void LayoutTriesEachSetOfFormattedTicksOnlyOnce()
    {
        var format = TickFormat.Fixed(1);
        var domain = new PreparedDomain(ExactNumber.FromInteger(1), ExactNumber.FromInteger(100));
        foreach (var kind in new[] { ScaleKind.Linear, ScaleKind.Log10, ScaleKind.SquareRoot })
        {
            var choices = Ticks.ListExact(domain, 10, kind, wholeNumbers: false, format.IsExact);
            Assert.NotEmpty(choices);
            for (var i = 0; i < choices.Length; i++)
            {
                var ticks = choices[i];
                Assert.All(ticks, tick => Assert.True(format.IsExact(tick.Value)));
                Assert.DoesNotContain(choices.Take(i), earlier => earlier.AsSpan().SequenceEqual(ticks.AsSpan()));
            }
        }
    }

    [Theory]
    [InlineData(0.121, 0.124)]
    [InlineData(0.202, 0.208)]
    public void AutomaticTicksThatAllNeedRoundingAreAnError(double start, double end)
    {
        // The second range has a tick on each side of 20.5%. The two labels differ, but both are wrong.
        var axis = Axis.Linear(new Range<double>(start, end)).WithTickFormat(TickFormat.Percent(0));
        foreach (var vertical in new[] { false, true })
        {
            var problem = Assert.Single(Faults(axis, vertical));
            Assert.Equal((PlotDiagnosticCode.InvalidData, vertical ? "y" : "x"), (problem.Code, problem.Channel));
            Assert.Contains("without rounding", problem.Message, StringComparison.Ordinal);
            Assert.Contains(" %'", problem.Message, StringComparison.Ordinal);
        }

        Assert.NotEmpty(Labels(Layout(Draw(axis.WithTickFormat(TickFormat.Percent(1))), CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void NonlinearAndCountAxesTakeAFormat()
    {
        var log = Axis.Log10(new Range<decimal>(0.01m, 1)).WithTickFormat(TickFormat.Percent(0));
        Assert.Equal(["1 %", "10 %", "100 %"], Labels(Layout(Draw(log), CultureInfo.InvariantCulture)));

        // Without a format, the ticks are the squares of 0, 0.5, 1 and so on.
        var root = Axis.SquareRoot(new Range<int>(0, 9)).WithTickFormat(TickFormat.Fixed(0));
        Assert.Equal(["0", "1", "4", "9"], Labels(Layout(Draw(root), CultureInfo.InvariantCulture)));

        var counts = Figure.Single(Panel.Create(Mark.Counts(Column.Copy(["A", "A", "B"]))).WithY(Axis.Linear().WithTickFormat(TickFormat.Fixed(1))));
        Assert.Equal(["0.0", "1.0", "2.0"], Labels(Layout(counts, CultureInfo.InvariantCulture), LabelRole.YTick));
    }

    [Fact]
    public void ASmallPageKeepsTheExactTicksThatFitIt()
    {
        var x = Axis.SquareRoot(new Range<int>(0, 3)).WithTickFormat(TickFormat.Fixed(0));
        var figure = Figure.Single(Panel.Create().WithX(x).WithY(Axis.Linear(new Range<int>(0, 1))));
        Assert.Equal(["0", "1"], Labels(Layout(figure, CultureInfo.InvariantCulture, new(64, 480))));

        // The ticks are still exact on a page that is too small for them, so the format is not at fault.
        Assert.False(figure.Prepare(Token).TryLayout(
            new SizeD(44, 480), Figure.CreateDefaultTextStyle(12), CultureInfo.InvariantCulture, Token, out _, out var faults));
        Assert.Equal((PlotDiagnosticCode.NotEnoughSpace, "x"), (Assert.Single(faults).Code, faults[0].Channel));
    }

    [Fact]
    public void AWiderPageNeverLosesAFormattedAxisThatFits()
    {
        // Each of these axes has at least two whole numbers inside its limits.
        var format = TickFormat.Fixed(0);
        foreach (var axis in new[]
        {
            Axis.Linear(new Range<int>(0, 3)), Axis.Linear(new Range<decimal>(0.5m, 2.5m)), Axis.SquareRoot(new Range<int>(0, 3)),
            Axis.SquareRoot(new Range<int>(2, 5)), Axis.Log10(new Range<int>(2, 5)), Axis.Log10(new Range<decimal>(0.01m, 1000)),
        })
        {
            var figure = Figure.Single(
                Panel.Create().WithX(axis.WithTickFormat(format)).WithY(Axis.Linear(new Range<int>(0, 1)))).Prepare(Token);
            var fits = false;
            for (var width = 30; width <= 640; width += 10)
            {
                var result = figure.TryLayout(
                    new SizeD(width, 480), Figure.CreateDefaultTextStyle(12), CultureInfo.InvariantCulture, Token, out _, out var faults);
                Assert.True(result || !fits, $"The axis fits a narrower page than {width}.");
                Assert.All(faults, fault => Assert.Equal(PlotDiagnosticCode.NotEnoughSpace, fault.Code));
                fits = result;
            }

            Assert.True(fits);
        }
    }

    [Fact]
    public void NonlinearAxesUseOtherExactPositionsWhenTheUsualOnesNeedRounding()
    {
        // The usual ticks of the first axis are at squares such as 2.25.
        foreach (var axis in new[] { Axis.SquareRoot(new Range<int>(2, 5)), Axis.Log10(new Range<int>(2, 5)) })
        {
            var layout = Layout(Draw(axis.WithTickFormat(TickFormat.Fixed(0))), CultureInfo.InvariantCulture);
            Assert.Equal(["2", "3", "4", "5"], Labels(layout));
            foreach (var label in layout.Labels.Where(label => label.Role == LabelRole.XTick))
            {
                var expected = layout.Panels[0].X!.ToPosition(int.Parse(label.Text, CultureInfo.InvariantCulture));
                Assert.Equal(expected, label.Box.X + (label.Box.Width / 2), 9);
            }
        }

        // Whole percentages cannot write the first power of ten, but can write the others.
        var decades = Axis.Log10(new Range<decimal>(0.001m, 10)).WithTickFormat(TickFormat.Percent(0));
        Assert.Equal(["1 %", "10 %", "100 %", "1000 %"], Labels(Layout(Draw(decades), CultureInfo.InvariantCulture)));

        // One power of ten is not enough to read a scale, so this axis has steps of one.
        var narrow = Axis.Log10(new Range<decimal>(0.05m, 2)).WithTickFormat(TickFormat.Fixed(0));
        Assert.Equal(["1", "2"], Labels(Layout(Draw(narrow), CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void ARepeatedAutomaticLabelIsNamedBeforeARoundedOne()
    {
        // The first tick reads 0. The ones after it all read 1.
        var axis = Axis.Linear(new Range<decimal>(0.25m, 1.1m)).WithTickFormat(TickFormat.Fixed(0));
        foreach (var vertical in new[] { false, true })
        {
            var problem = Assert.Single(Faults(axis, vertical));
            Assert.Equal((PlotDiagnosticCode.InvalidData, vertical ? "y" : "x"), (problem.Code, problem.Channel));
            Assert.Contains("read '1'", problem.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AFormattedLabelIsMeasuredBeforeItIsPlaced()
    {
        // The two numbers alone would fit on this page.
        var axis = Axis.Linear(new Range<int>(0, 1)).WithTicks([0, 1]);
        SizeD narrow = new(150, 100);
        Assert.NotNull(Layout(Draw(axis), CultureInfo.InvariantCulture, narrow));
        var problem = Assert.Single(Faults(axis.WithTickFormat(TickFormat.Percent(20)), vertical: false, narrow));
        Assert.Equal((PlotDiagnosticCode.NotEnoughSpace, "x"), (problem.Code, problem.Channel));
    }

    [Fact]
    public void ACultureThatWouldMisleadGivesInvariantLabels()
    {
        ExactNumber[] values = [ExactNumber.FromInteger(-1), ExactNumber.FromInteger(1)];
        Assert.Equal(["-1.0", "1.0"], TickFormat.Fixed(1).Write(values, Culture(format => format.NegativeSign = " ")));
        Assert.Equal(["-100 %", "100 %"], TickFormat.Percent(0).Write(values, Culture(format => format.PercentSymbol = "")));

        // This sign would make -1 read as 21. Keep the whole axis in one culture, including the decimal separator.
        var ambiguous = Culture(format =>
        {
            format.NegativeSign = "2";
            format.NumberDecimalSeparator = ",";
        });
        Assert.Equal(["-1.0", "1.0", "21.0"], TickFormat.Fixed(1).Write([.. values, ExactNumber.FromInteger(21)], ambiguous));
        Assert.Equal(["1,0", "1,0"], TickFormat.Fixed(1).Write([values[1], values[1]], ambiguous));
    }

    [Fact]
    public void GridLinesFollowTheTicksThatAFormatLeaves()
    {
        // Without a format this axis has five ticks. One decimal place leaves those at 0, 0.5 and 1.
        SizeD low = new(640, 200);
        var axis = Axis.Linear(new Range<int>(0, 1)).WithGridLines();
        Assert.Equal(5, GridHeights(Layout(Draw(axis, vertical: true), CultureInfo.InvariantCulture, low)).Length);
        foreach (var chosen in new[] { axis.WithTickFormat(TickFormat.Fixed(1)), Axis.Linear(new Range<int>(0, 1)).WithTickFormat(TickFormat.Fixed(1)).WithGridLines() })
        {
            var layout = Layout(Draw(chosen, vertical: true), CultureInfo.InvariantCulture, low);
            var scale = layout.Panels[0].Y!;
            Assert.Equal(["0.0", "0.5", "1.0"], Labels(layout, LabelRole.YTick));
            var heights = GridHeights(layout);
            Assert.Equal(3, heights.Length);
            for (var i = 0; i < heights.Length; i++)
            {
                Assert.Equal(scale.ToPosition(i * 0.5m), heights[i], 0.001);
            }
        }

        // A label that is rounded leaves its line at the exact value, and an axis without ticks has neither.
        var rounded = Layout(Draw(axis.WithTicks([0.145]).WithTickFormat(TickFormat.Percent(0)), vertical: true), CultureInfo.InvariantCulture, low);
        Assert.Equal(["15 %"], Labels(rounded, LabelRole.YTick));
        Assert.Equal(rounded.Panels[0].Y!.ToPosition(0.145), Assert.Single(GridHeights(rounded)), 0.001);
        var hidden = Layout(Draw(axis.WithTicks<int>([]).WithTickFormat(TickFormat.Percent(0)), vertical: true), CultureInfo.InvariantCulture, low);
        Assert.Empty(Labels(hidden, LabelRole.YTick));
        Assert.Empty(GridHeights(hidden));
    }

    [Fact]
    public void APanelCanTakeASharedFormatAndKeepItsOwnGridLines()
    {
        var points = Plots.Points([0, 1], [0, 1]);
        var figure = Figure.Grid(
            1, 2, points.WithY(Axis.Linear().WithGridLines()), points.WithY(Axis.Linear().WithTickFormat(TickFormat.Percent(0)))).WithSharedY();
        var layout = Layout(figure, CultureInfo.InvariantCulture);
        var labels = Labels(layout, LabelRole.YTick);
        Assert.All(labels, label => Assert.EndsWith(" %", label, StringComparison.Ordinal));

        // The two panels have the same labels, but only one has lines.
        Assert.Equal(labels[..(labels.Length / 2)], labels[(labels.Length / 2)..]);
        Assert.Equal(labels.Length / 2, GridHeights(layout).Length);
    }

    [Fact]
    public void LongTitlesBreakBesideFormattedLabels()
    {
        const string title = "Share of all pupils who completed each stage of the tutoring program in their first year of entry";
        SizeD small = new(320, 240);
        var axis = Axis.Linear(new Range<int>(0, 1)).WithTitle(title);
        var plain = Lay(axis);
        var formatted = Lay(axis.WithTickFormat(TickFormat.Percent(3)));
        Assert.Contains("50.000 %", Labels(formatted, LabelRole.YTick));

        // The labels are wider, so the plot area is narrower. The titles still break, and all their words are there.
        Assert.True(formatted.Panels[0].PlotArea.Width < plain.Panels[0].PlotArea.Width);
        foreach (var role in new[] { LabelRole.XTitle, LabelRole.YTitle })
        {
            var lines = Labels(formatted, role);
            Assert.InRange(lines.Length, 2, 3);
            Assert.Equal(title, string.Join(' ', lines));
        }

        var boxes = formatted.Labels.Select(label => label.Box).ToArray();
        for (var i = 0; i < boxes.Length; i++)
        {
            Assert.True(boxes[i].X >= 0 && boxes[i].Y >= 0 && boxes[i].Right <= small.Width && boxes[i].Bottom <= small.Height);
            for (var j = 0; j < i; j++)
            {
                Assert.False(
                    boxes[i].X < boxes[j].Right - 1e-6 && boxes[j].X < boxes[i].Right - 1e-6
                        && boxes[i].Y < boxes[j].Bottom - 1e-6 && boxes[j].Y < boxes[i].Bottom - 1e-6,
                    $"'{formatted.Labels[i].Text}' overlaps '{formatted.Labels[j].Text}'.");
            }
        }

        PlotLayout Lay(Axis both) =>
            Layout(Figure.Single(Panel.Create().WithX(both).WithY(both)), CultureInfo.InvariantCulture, small);
    }

    [Fact]
    public void SharedPanelsTakeOneFormatAndRejectAnother()
    {
        var percent = TickFormat.Percent(0);
        var points = Plots.Points([0, 1], [0, 1]);
        var ticks = Axis.Linear().WithTicks([0, 1]);

        // One panel gives the positions and the other gives the format.
        var grid = Share(ticks, Axis.Linear().WithTickFormat(percent));
        Assert.Equal(["0 %", "100 %", "0 %", "100 %"], Labels(Layout(grid, CultureInfo.InvariantCulture)));
        Assert.True(Share(ticks.WithTickFormat(percent), Axis.Linear().WithTickFormat(TickFormat.Percent(0))).TryPrepare(out _, out _));

        Check(Share(Axis.Linear().WithTickFormat(percent), Axis.Linear().WithTickFormat(TickFormat.Percent(1))), "the same tick format");
        var literal = Axis.Linear().WithTicks([0, 1], ["low", "high"]);
        Check(Share(literal, Axis.Linear().WithTickFormat(percent)), "not both");
        Check(Share(Axis.Linear().WithTickFormat(percent), literal), "not both");

        Figure Share(Axis left, Axis right) => Figure.Grid(1, 2, points.WithX(left), points.WithX(right)).WithSharedX();

        static void Check(Figure figure, string requirement)
        {
            Assert.False(figure.TryPrepare(out _, out var faults));
            var problem = Assert.Single(faults);
            Assert.Equal((PlotDiagnosticCode.InvalidData, "x"), (problem.Code, problem.Channel));
            Assert.Contains("'panel-1'", problem.Message, StringComparison.Ordinal);
            Assert.Contains("'panel-2'", problem.Message, StringComparison.Ordinal);
            Assert.Contains(requirement, problem.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void PreparationRejectsLiteralLabelsAndOtherKindsOfAxis()
    {
        var percent = TickFormat.Percent(0);
        Check(Axis.Linear().WithTicks([0, 1], ["low", "high"]).WithTickFormat(percent), PlotDiagnosticCode.InvalidData);
        Check(Axis.Linear().WithTickFormat(percent).WithTicks([0, 1], ["low", "high"]), PlotDiagnosticCode.InvalidData);
        Check(Axis.Utc().WithTickFormat(percent), PlotDiagnosticCode.AxisTypeMismatch);
        Check(Axis.Category().WithTickFormat(percent), PlotDiagnosticCode.AxisTypeMismatch);

        static void Check(Axis axis, PlotDiagnosticCode code)
        {
            Assert.False(Figure.Single(Panel.Create().WithX(axis)).TryPrepare(out _, out var faults));
            var problem = Assert.Single(faults);
            Assert.Equal((code, "panel-1", "x"), (problem.Code, problem.Panel, problem.Channel));
        }
    }

    [Fact]
    public void FormatsCompareByKindAndPlacesAndAxesKeepThem()
    {
        Assert.Equal(TickFormat.Fixed(2), TickFormat.Fixed(2));
        Assert.Equal(TickFormat.Fixed(2).GetHashCode(), TickFormat.Fixed(2).GetHashCode());
        Assert.NotEqual(TickFormat.Fixed(2), TickFormat.Fixed(1));
        Assert.NotEqual(TickFormat.Fixed(2), TickFormat.Percent(2));
        Assert.Throws<ArgumentOutOfRangeException>("decimals", () => TickFormat.Fixed(-1));
        Assert.Throws<ArgumentOutOfRangeException>("decimals", () => TickFormat.Percent(29));
        Assert.Throws<ArgumentNullException>("format", () => Axis.Linear().WithTickFormat(null!));

        var format = TickFormat.Fixed(2);
        Assert.Equal(Axis.Linear(), Axis.Linear().WithTickFormat(format).WithTickFormat(TickFormat.Automatic));
        AssertSame(axis => axis.WithTitle("Share"));
        AssertSame(axis => axis.WithMargin(0.1));
        AssertSame(axis => axis.Reverse());
        AssertSame(axis => axis.WithTicks([1, 2]));
        AssertSame(axis => axis.WithTicks([1, 2], ["a", "b"]));
        AssertSame(axis => axis.WithTicks([1, 2]).WithAutomaticTicks());

        void AssertSame(Func<Axis, Axis> change)
        {
            var expected = change(Axis.Linear()).WithTickFormat(format);
            Assert.Equal(expected, change(Axis.Linear().WithTickFormat(format)));
            Assert.Equal(expected.GetHashCode(), change(Axis.Linear().WithTickFormat(format)).GetHashCode());
            Assert.NotEqual(expected, change(Axis.Linear()));
        }
    }

    [Fact]
    public void TheLayoutAndTheFigureGiveTheSamePng()
    {
        var figure = Axiotypic.Plot.FSharp.Tests.Gallery.ecdf();
        using var direct = new MemoryStream();
        using var saved = new MemoryStream();
        figure.WritePng(direct, 0.5, Token);
        figure.Layout(Token).WritePng(saved, 0.5, Token);
        Assert.Equal(direct.ToArray(), saved.ToArray());
    }

    private static CultureInfo Culture(Action<NumberFormatInfo> change)
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        change(culture.NumberFormat);
        return culture;
    }

    private static Figure Draw(Axis axis, bool vertical = false) =>
        Figure.Single(vertical ? Panel.Create().WithY(axis) : Panel.Create().WithX(axis));

    private static PlotLayout Layout(Figure figure, CultureInfo culture, SizeD? size = null) =>
        figure.Layout(size ?? _size, Figure.CreateDefaultTextStyle(12), culture);

    private static ImmutableArray<PlotDiagnostic> Faults(Axis axis, bool vertical, SizeD? size = null)
    {
        Assert.False(Draw(axis, vertical).Prepare().TryLayout(
            size ?? _size, Figure.CreateDefaultTextStyle(12), CultureInfo.InvariantCulture, Token, out _, out var faults));
        return faults;
    }

    /// <summary>Reads the heights of the horizontal grid lines, from the bottom up.</summary>
    private static double[] GridHeights(PlotLayout layout) =>
        [.. XDocument.Parse(SvgFile.Write(layout.Picture)).Descendants().Where(element => element.Attribute("stroke-opacity")?.Value == "0.165")
            .SelectMany(element => element.Attribute("d")!.Value.Split('M', StringSplitOptions.RemoveEmptyEntries))
            .Select(part => SvgFile.ReadPart(part)[0].Y).OrderDescending()];

    private static string[] Labels(PlotLayout layout, LabelRole role = LabelRole.XTick) =>
        [.. layout.Labels.Where(label => label.Role == role).Select(label => label.Text)];
}
