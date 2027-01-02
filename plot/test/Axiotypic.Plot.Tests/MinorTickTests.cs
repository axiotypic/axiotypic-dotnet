// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;
using Axiotypic.Plot.Raster;
using Gallery = Axiotypic.Plot.FSharp.Tests.Gallery;

namespace Axiotypic.Plot.Tests;

public class MinorTickTests
{
    private const double MajorLength = 5;
    private const double MinorLength = 3;

    // An SVG file has three decimals.
    private const double Tolerance = 0.001;

    // The common logarithms of 2 and 5, which add up to 1.
    private const double Log2 = 0.301029995663981;
    private const double Log5 = 0.698970004336019;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Axis Ten => Axis.Linear(new Range<int>(0, 10));

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void EachDecadeHasTheSameSpacing(bool explicitMajors, bool reverse)
    {
        var axis = Axis.Log10(new Range<int>(1, 100)).WithMinorTicks([2, 5, 20, 50]);
        axis = explicitMajors ? axis.WithTicks([1, 10, 100]) : axis;
        var layout = Draw(axis: reverse ? axis.Reverse() : axis);
        var area = layout.Panels[0].PlotArea;
        var shares = AxisSvg.Marks(layout).X
            .Select(mark => (Share: (mark.Position - area.X) / area.Width, mark.Length))
            .Select(mark => (Share: reverse ? 1 - mark.Share : mark.Share, mark.Length))
            .OrderBy(mark => mark.Share).ToArray();

        Assert.Equal(7, shares.Select(mark => Math.Round(mark.Share, 4)).Distinct().Count());
        Assert.Equal(
            [MajorLength, MinorLength, MinorLength, MajorLength, MinorLength, MinorLength, MajorLength],
            shares.Select(mark => mark.Length));
        double[] expected = [0, Log2 / 2, Log5 / 2, 0.5, (1 + Log2) / 2, (1 + Log5) / 2, 1];
        Assert.All(expected.Zip(shares), pair => Assert.Equal(pair.First, pair.Second.Share, Tolerance / area.Width));

        string[] labels = ["1", "10", "100"];
        Assert.Equal(labels, XLabels(layout));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void EachGridSettingDrawsItsOwnLines(bool major, bool minor)
    {
        foreach (var axis in new[] { Ten, Ten.Reverse() })
        {
            var chosen = axis.WithTicks([0, 5, 10]).WithMinorTicks([1, 2]).WithGridLines(major).WithMinorGridLines(minor);
            var layout = FixedTextLayout.Create(Figure.Single(Plots.Points([1, 2], [1, 2]).WithX(chosen).WithY(chosen)).Prepare(Token));
            var area = layout.Panels[0].PlotArea;
            int[] values = [.. major ? [0, 5, 10] : Array.Empty<int>(), .. minor ? [1, 2] : Array.Empty<int>()];
            var shares = values.Select(value => axis.IsReversed ? 1 - (value / 10.0) : value / 10.0).Order().ToArray();
            var lines = AxisSvg.Lines(layout);
            var columns = lines.Where(line => line[0].X == line[1].X).OrderBy(line => line[0].X).ToArray();
            var rows = lines.Where(line => line[0].Y == line[1].Y).OrderByDescending(line => line[0].Y).ToArray();
            Assert.Equal(2 * shares.Length, lines.Length);
            Assert.Equal((shares.Length, shares.Length), (columns.Length, rows.Length));
            for (var i = 0; i < shares.Length; i++)
            {
                var (x, y) = (area.X + (shares[i] * area.Width), area.Bottom - (shares[i] * area.Height));
                FixedTextLayout.CheckSegment(columns[i], new(x, area.Y), new(x, area.Bottom));
                FixedTextLayout.CheckSegment(rows[i], new(area.X, y), new(area.Right, y));
            }
        }
    }

    [Fact]
    public void AnAutomaticMajorTickReplacesAMinorTickInTheSamePlace()
    {
        // The automatic ticks are at the even tenths. Three times 0.1 is not the double nearest to 0.3, and six times 0.1 is not
        // the one nearest to 0.6, so some of these values miss a major tick by a rounding error.
        var unit = Axis.Linear(new Range<int>(0, 1));
        var values = Enumerable.Range(0, 11).Select(i => i * 0.1).ToArray();
        Assert.NotEqual(0.6, values[6]);
        foreach (var axis in new[] { unit, unit.Reverse() })
        {
            var plain = Draw(axis);
            Assert.Contains("0.6", XLabels(plain));
            var majors = AxisSvg.Marks(plain).X;
            var ticked = axis.WithMinorTicks(values);
            var marks = AxisSvg.Marks(Draw(ticked)).X;
            Assert.Equal(majors, marks.Where(mark => mark.Length == MajorLength));
            Assert.Equal(11, marks.Length);
            Assert.Equal(11, marks.Select(mark => mark.Position).Distinct().Count());

            // A line at a covered position belongs to the major tick.
            Assert.Equal(11, AxisSvg.Lines(Draw(ticked.WithGridLines().WithMinorGridLines())).Length);
            Assert.Equal(11 - majors.Length, AxisSvg.Lines(Draw(ticked.WithMinorGridLines())).Length);
        }
    }

    [Fact]
    public void AFloatMinorTickDoesNotDoubleAnAutomaticMajorTick()
    {
        // The float nearest to 0.6 is farther from it than a double's rounding error, but three decimals cannot tell them apart.
        var unit = Axis.Linear(new Range<int>(0, 1));
        foreach (var axis in new[] { unit, unit.Reverse() })
        {
            var majors = AxisSvg.Marks(Draw(axis)).X;
            var ticked = axis.WithMinorTicks([0.6f]);
            Assert.Equal(majors, AxisSvg.Marks(Draw(ticked)).X);
            Assert.Equal(majors.Length, AxisSvg.Lines(Draw(ticked.WithGridLines().WithMinorGridLines())).Length);
            Assert.Empty(AxisSvg.Lines(Draw(ticked.WithMinorGridLines())));
        }
    }

    [Fact]
    public void MinorTicksThatShareAPositionDrawOneMark()
    {
        // The first axis is far too long to show two neighboring integers apart. The second is short enough.
        long[] neighbors = [1L << 53, (1L << 53) + 1];
        var far = Axis.Linear(new Range<long>(0, 1L << 55)).WithTicks<long>([]).WithMinorTicks(neighbors).WithMinorGridLines();
        var near = Axis.Linear(new Range<long>(1L << 53, (1L << 53) + 2)).WithTicks<long>([]).WithMinorTicks(neighbors).WithMinorGridLines();
        Assert.Equal((1, 1), Count(far));
        Assert.Equal((2, 2), Count(near));

        static (int Marks, int Lines) Count(Axis axis)
        {
            var layout = Draw(axis);
            return (AxisSvg.Marks(layout).X.Length, AxisSvg.Lines(layout).Length);
        }
    }

    [Fact]
    public void InvalidPositionsFailAtTheCall()
    {
        Assert.Throws<ArgumentNullException>("values", () => Ten.WithMinorTicks<int>(null!));
        Assert.Throws<ArgumentException>("values", () => Ten.WithMinorTicks([2, 2]));
        Assert.Throws<ArgumentException>("values", () => Ten.WithMinorTicks([2, 1]));
        Assert.Throws<ArgumentException>("values", () => Ten.WithMinorTicks([0.0, -0.0]));
        Assert.Throws<ArgumentException>("values", () => Ten.WithMinorTicks([1, double.NaN]));
        Assert.Throws<ArgumentException>("values", () => Ten.WithMinorTicks([1, double.PositiveInfinity]));
    }

    [Fact]
    public void OnePositionCannotBeMajorAndMinor()
    {
        // The order of the calls does not matter, and neither do literal labels or whether the tick is in view.
        foreach (var axis in new[]
        {
            Ten.WithTicks([0.1, 20]).WithMinorTicks([0.1, 0.2]),
            Ten.WithMinorTicks([0.1, 0.2]).WithTicks([0.1, 20], ["low", "high"]),
        })
        {
            var fault = Fault(Plots.Points([1], [1]).WithX(axis));
            Assert.Equal((PlotDiagnosticCode.InvalidData, "panel-1", "x"), (fault.Code, fault.Panel, fault.Channel));
            Assert.Equal("The x axis of panel 'panel-1' has both a major and a minor tick at 0.1. Keep only one of them.", fault.Message);
        }

        var hidden = Fault(Plots.Points([1], [1]).WithY(Ten.WithTicks([20]).WithMinorTicks([20])));
        Assert.Equal((PlotDiagnosticCode.InvalidData, "y"), (hidden.Code, hidden.Channel));
    }

    [Fact]
    public void TheAxisMustBeAbleToPlaceEachMinorTick()
    {
        var zero = Fault(Plots.Points([1, 10], [1, 2]).WithX(Axis.Log10().WithMinorTicks([0, 2])));
        Assert.Equal((PlotDiagnosticCode.InvalidData, "x"), (zero.Code, zero.Channel));
        var negative = Fault(Plots.Points([1, 10], [1, 2]).WithY(Axis.SquareRoot().WithMinorTicks([-1, 2])));
        Assert.Equal((PlotDiagnosticCode.InvalidData, "y"), (negative.Code, negative.Channel));

        var category = Fault(Plots.Bars(["A", "B"], [1, 2]).WithX(Axis.Category().WithMinorTicks([1])));
        Assert.Equal((PlotDiagnosticCode.AxisTypeMismatch, "A category axis cannot use minor ticks."), (category.Code, category.Message));
        var start = DateTimeOffset.UnixEpoch;
        var time = Fault(Plots.Points([start, start.AddDays(1)], [1, 2]).WithX(Axis.Utc().WithUtcTicks([start]).WithMinorTicks([start.UtcTicks])));
        Assert.Equal((PlotDiagnosticCode.AxisTypeMismatch, "A UTC time axis cannot use minor ticks."), (time.Code, time.Message));
    }

    [Theory]
    [InlineData("automatic")]
    [InlineData("chosen")]
    [InlineData("hidden")]
    [InlineData("equal units")]
    public void NothingElseOnThePageMoves(string majors)
    {
        // The values outside the data would change the limits if they counted.
        var x = Axis.Linear().WithTitle("Dose");
        x = majors switch
        {
            "chosen" => x.WithTicks([1, 3], ["low", "high"]),
            "hidden" => x.WithTicks<int>([]),
            _ => x,
        };
        var panel = Plots.Points([1.0, 2, 3], [1.0, 3, 2]).WithEqualUnits(majors == "equal units");
        var plain = Figure.Single(panel.WithX(x).WithY(x)).Prepare(Token);
        var minor = x.WithMinorTicks([-50, 1.3, 1.7, 2.9, 80]).WithMinorGridLines();
        var ticked = Figure.Single(panel.WithX(minor).WithY(minor)).Prepare(Token);
        Assert.Equal(plain.Summary, ticked.Summary);
        Assert.Equal(TableEmitter.Write(plain), TableEmitter.Write(ticked));
        foreach (var size in new SizeD[] { new(1200, 800), new(200, 160) })
        {
            var (before, after) = (Lay(plain, size), Lay(ticked, size));
            Assert.Equal<PlacedLabel>(before.Labels, after.Labels);
            Assert.Equal(before.Panels[0].PlotArea, after.Panels[0].PlotArea);
            var (first, second) = (AxisSvg.Marks(before), AxisSvg.Marks(after));
            Assert.Equal(first.X, second.X.Where(mark => mark.Length == MajorLength));
            Assert.Equal(first.Y, second.Y.Where(mark => mark.Length == MajorLength));
            Assert.Equal((3, 3), (second.X.Length - first.X.Length, second.Y.Length - first.Y.Length));

            // The marks end before the nearest text, even if there are no major labels to make room.
            var area = after.Panels[0].PlotArea;
            Assert.True(after.Labels.Where(label => label.Role is LabelRole.XTitle or LabelRole.XTick)
                .All(label => label.Box.Y > area.Bottom + MinorLength));
            Assert.True(after.Labels.Where(label => label.Role is LabelRole.YTitle or LabelRole.YTick)
                .All(label => label.Box.Right < area.X - MinorLength));
        }

        static PlotLayout Lay(PreparedFigure figure, SizeD size)
        {
            var layout = FigureLayout.Create(figure, size, new FixedTextMeasurer(), out var diagnostics, Token);
            Assert.Empty(diagnostics);
            return layout!;
        }
    }

    [Fact]
    public void NoLimitsGiveNoMinorTicks()
    {
        var empty = Plots.Points(Array.Empty<int>(), Array.Empty<int>()).WithX(Axis.Linear().WithMinorTicks([1, 2]).WithMinorGridLines());
        var layout = FixedTextLayout.Create(Figure.Single(empty).Prepare(Token));
        Assert.Null(layout.Panels[0].X);
        Assert.Empty(AxisSvg.Marks(layout).X);
        Assert.Empty(AxisSvg.Lines(layout));
    }

    [Fact]
    public void OneRequestServesEveryPanelOfASharedAxis()
    {
        var (left, right) = (Plots.Line([0, 4], [0, 1]), Plots.Line([2, 10], [0, 1]));
        var minor = Axis.Linear().WithMargin(0).WithMinorTicks([1, 9, 30]);
        var panels = Figure.Grid(1, 2, left, right.WithX(minor.WithMinorGridLines())).WithSharedX().Prepare(Token).Panels;
        Assert.Equal([0.1, 0.9], panels[0].X.MinorTicks.Select(tick => tick.Fraction));
        Assert.True(panels[0].X.MinorTicks.AsSpan().Overlaps(panels[1].X.MinorTicks.AsSpan()));

        // Each panel chooses its own lines.
        Assert.Equal([false, true], panels.Select(panel => panel.X.MinorGridLines));
        Assert.True(Figure.Grid(1, 2, left.WithX(minor), right.WithX(Axis.Linear().WithMinorTicks([1m, 9m, 30m]))).WithSharedX().TryPrepare(out _, out _));
    }

    [Fact]
    public void EqualNumbersOfDifferentTypesAreOneRequest()
    {
        // The two types write this number differently, but a minor tick shows no text.
        var (single, wide) = (Axis.Linear().WithMinorTicks([0.3f]), Axis.Linear().WithMinorTicks([(double)0.3f]));
        Assert.Equal(single, wide);
        Assert.Equal(single.GetHashCode(), wide.GetHashCode());
        var line = Plots.Line([0, 1], [0, 1]);
        Assert.Single(Figure.Grid(1, 2, line.WithX(single), line.WithX(wide)).WithSharedX().Prepare(Token).Panels[1].X.MinorTicks);

        // A major tick does show it.
        Assert.NotEqual(Axis.Linear().WithTicks([0.3f]), Axis.Linear().WithTicks([(double)0.3f]));
    }

    [Fact]
    public void AConflictOnASharedAxisNamesBothPanels()
    {
        var line = Plots.Line([0, 4], [0, 1]);
        var minor = Axis.Linear().WithMinorTicks([1, 3]);
        var major = Axis.Linear().WithTicks([0, 3]);
        Check(minor, Axis.Linear().WithMinorTicks([1, 2]), "the same minor tick positions");
        Check(minor, major, "different positions for major and minor ticks");
        Check(major, minor, "different positions for major and minor ticks");

        // The second panel sets both kinds, so it alone has the fault.
        var both = Figure.Grid(1, 2, line.WithX(major), line.WithX(major.WithMinorTicks([1, 3]))).WithSharedX();
        Assert.False(both.TryPrepare(out _, out var own));
        Assert.Equal("panel-2", Assert.Single(own).Panel);

        void Check(Axis first, Axis second, string requirement)
        {
            Assert.False(Figure.Grid(1, 2, line.WithX(first), line.WithX(second)).WithSharedX().TryPrepare(out _, out var faults));
            var fault = Assert.Single(faults);
            Assert.Equal((PlotDiagnosticCode.InvalidData, "x"), (fault.Code, fault.Channel));
            Assert.Contains("'panel-1'", fault.Message, StringComparison.Ordinal);
            Assert.Contains("'panel-2'", fault.Message, StringComparison.Ordinal);
            Assert.Contains(requirement, fault.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AnAxisCopiesThePositionsAndComparesThem()
    {
        int[] values = [1, 2];
        var axis = Axis.Linear().WithMinorTicks(values);
        var hash = axis.GetHashCode();
        values[0] = 0;
        Assert.Equal(Axis.Linear().WithMinorTicks([1, 2]), axis);
        Assert.Equal(hash, Axis.Linear().WithMinorTicks([1, 2]).GetHashCode());
        Assert.NotEqual(Axis.Linear(), axis);
        Assert.NotEqual(Axis.Linear().WithTicks([1, 2]), axis);
        Assert.NotEqual(Axis.Linear().WithMinorTicks([1, 3]), axis);
        Assert.Equal(Axis.Linear(), axis.WithMinorTicks<int>([]));
        Assert.NotEqual(Axis.Linear().WithGridLines(), Axis.Linear().WithMinorGridLines());
        Assert.NotEqual(Axis.Linear().WithGridLines().GetHashCode(), Axis.Linear().WithMinorGridLines().GetHashCode());
    }

    [Fact]
    public void OtherSettingsKeepTheMinorTicksAndTheirLines()
    {
        AssertSame(axis => axis.WithTitle("Dose"));
        AssertSame(axis => axis.WithMargin(0.1));
        AssertSame(axis => axis.Reverse());
        AssertSame(axis => axis.WithTicks([1, 2]));
        AssertSame(axis => axis.WithTicks([1, 2], ["a", "b"]));
        AssertSame(axis => axis.WithUtcTicks([DateTimeOffset.UnixEpoch]));
        AssertSame(axis => axis.WithUtcTicks([DateTimeOffset.UnixEpoch], ["epoch"]));
        AssertSame(axis => axis.WithTicks([1, 2]).WithAutomaticTicks());
        AssertSame(axis => axis.WithTickFormat(TickFormat.Percent(0)));
        AssertSame(axis => axis.WithGridLines());

        static void AssertSame(Func<Axis, Axis> change)
        {
            var expected = Add(change(Axis.Linear()));
            Assert.Equal(expected, change(Add(Axis.Linear())));
            Assert.NotEqual(expected, change(Axis.Linear()));
        }

        static Axis Add(Axis axis) => axis.WithMinorTicks([3, 4]).WithMinorGridLines();
    }

    [Fact]
    public void RemovedMinorTicksLeaveTheFileAsItWas()
    {
        // MarginTests checks the bytes of the same figures against digests from before this setting.
        var never = UnchangedFigures.Automatic(axis => axis.WithMargin(0));
        var removed = UnchangedFigures.Automatic(
            axis => axis.WithMargin(0).WithMinorTicks([1, 2]).WithMinorGridLines().WithMinorTicks<int>([]));
        Assert.All(never.Zip(removed), pair => Assert.Equal(Write(pair.First.Figure), Write(pair.Second.Figure)));

        static byte[] Write(Figure figure)
        {
            using var output = new MemoryStream();
            figure.WriteSvg(output);
            return output.ToArray();
        }
    }

    [Theory]
    [InlineData(PlotTheme.Light)]
    [InlineData(PlotTheme.Dark)]
    public void BothLanguagesGiveOnePngFromOneLayout(PlotTheme theme)
    {
        var dose = Axis.Log10(new Range<int>(1, 100)).WithTitle("Dose (mg)").WithGridLines();
        var response = Axis.Linear(new Range<int>(0, 50)).WithTitle("Response (%)").WithGridLines();
        var plain = Make(dose, response);
        var ticked = Make(dose.WithMinorTicks([2, 5, 20, 50]).WithMinorGridLines(), response.WithMinorTicks([5, 15, 25, 35, 45]));
        var layout = ticked.Layout(Token);
        var expected = Write(output => layout.WritePng(output, 2, Token));
        Assert.Equal(expected, Write(output => ticked.WritePng(output, 2, Token)));
        Assert.Equal(expected, Write(output => Gallery.minorTicks().WithTheme(theme).WritePng(output, 2, Token)));
        Assert.NotEqual(expected, Write(output => plain.WritePng(output, 2, Token)));

        Figure Make(Axis x, Axis y) =>
            Figure.Single(Plots.Points([2, 20, 50], [12, 31, 46]).WithX(x).WithY(y)).WithTitle("Response by dose").WithTheme(theme);

        static byte[] Write(Action<Stream> write)
        {
            using var output = new MemoryStream();
            write(output);
            return output.ToArray();
        }
    }

    /// <summary>Draws a short line with this horizontal axis. Only the axis matters, and its limits can leave the line out.</summary>
    private static PlotLayout Draw(Axis axis) =>
        FixedTextLayout.Create(Figure.Single(Plots.Line([1, 2], [1, 2]).WithX(axis)).Prepare());

    private static string[] XLabels(PlotLayout layout) =>
        [.. layout.Labels.Where(label => label.Role == LabelRole.XTick).Select(label => label.Text)];

    private static PlotDiagnostic Fault(Panel panel)
    {
        Assert.False(Figure.Single(panel).TryPrepare(out _, out var faults));
        return Assert.Single(faults);
    }
}
