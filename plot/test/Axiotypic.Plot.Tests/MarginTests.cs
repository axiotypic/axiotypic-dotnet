// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Plot.Tests;

public class MarginTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The version before the default margin wrote these files. See UnchangedFigures.
    private static readonly Dictionary<string, string> _automatic = new()
    {
        ["line"] = "465DE9F2F763FD375C8D9A6E400E90FEEAD0C9A3C700304FD5D50CB3DD908905",
        ["reversed and titled"] = "E3C5FBE67403F76822AE9E59688B1ABCA878E3D7EE51DDA2B596F7C6FD609743",
        ["neighboring integers"] = "97E8BDF2BB7E65BDA97319FC7030C811E7B9559B16F11318D7BEB2BA419E438C",
        ["bars"] = "52F0479380014FAA2C4A196F554DBC64B7C5E3E1F349989A8902C899C5ACC008",
        ["bars of both signs"] = "A283F59A1129EE54A2BB9BDF088288BD529C3481E08D2580766B29ACA404824B",
        ["histogram"] = "AFE49CD95DE8D8E78F9D20E37427F40D5BEBD97AB336DD1BC3960469E8F9207D",
        ["area"] = "89C35E2F9F023326FCF258784F9982D0B1B53E85EDD07DD256B7BB90AAB7A7B9",
        ["band"] = "D332FFD283A682487E8E8D6BDD2B2D3D91E565C73A3551930AF7EDCB35002F56",
        ["dates"] = "4312A9C6DF46E8CE2A67B770554F486CE064FF872ED82AA82972CEC2355213F6",
        ["logarithms and roots"] = "1AB232EBE443D9A6C4785F51EADE935CAFFF4D68C108F1ED8BEC3CC2E5E2CA29",
        ["one value"] = "A6DAE96FABBEF1B6386D9E8E594A08570A5E556E99A8C86DA01BC2E868562523",
        ["shared"] = "1B57622D41542DCFF2D84C6147DC2230A139F50D7C066BF3C1B04BF3BB4A2F64",
    };

    private static readonly Dictionary<string, string> _fixed = new()
    {
        ["line"] = "A2B51C06C016E438072D961F810A2C212522650379FC5C65603BA18549D6B19E",
        ["logarithms and roots"] = "04F60544D631AFA5171BF67A6839852FB518E3017BA6B0C533FDB4BE30179094",
        ["dates"] = "B09AB5EF5052DC929FE0C924E3BA7FD265FBC25455CF7C72FC766CC4EFEF2229",
        ["shared"] = "207C92B005AA2F5162C5FC228C0987D24330B3F2FA661593BF5CD60D84B0207C",
    };

    [Fact]
    public void AMarginOfZeroKeepsTheBytesFromBeforeTheMargin()
    {
        AssertDigests(_automatic, UnchangedFigures.Automatic(axis => axis.WithMargin(0)));

        // The default does change each figure, apart from the one with a single value.
        var changed = UnchangedFigures.Automatic(axis => axis).Where(item => Digest(item.Figure) != _automatic[item.Name]);
        Assert.Equal(_automatic.Keys.Except(["one value"]), changed.Select(item => item.Name));
    }

    [Fact]
    public void FixedLimitsKeepTheBytesFromBeforeTheMargin()
    {
        AssertDigests(_fixed, UnchangedFigures.Fixed());
    }

    [Fact]
    public void PointsHaveATwentiethOfTheRangeAtEachEnd()
    {
        var figure = Figure.Single(Plots.Points([1, 2, 3], [2, 5, 3]));

        var prepared = figure.Prepare(Token);
        AssertLimits("0.9", "3.1", prepared.Panels[0].X);
        AssertLimits("1.85", "5.15", prepared.Panels[0].Y);
        Assert.Equal("X from 0.9 to 3.1. Y from 1.85 to 5.15. layer-1 (Points), 3 rows.", prepared.Summary);

        // The rows keep the values that the caller gave.
        Assert.Equal([1, 2, 3], Assert.IsType<PreparedColumn<int>>(prepared.Panels[0].Layers[0].Channels[0]).Values.Values);
        Assert.Equal([2, 5, 3], Assert.IsType<PreparedColumn<int>>(prepared.Panels[0].Layers[0].Channels[1]).Values.Values);
    }

    [Fact]
    public void AMarkIsClearOfTheAxisLinesOnlyWithAMargin()
    {
        // The galleries of other packages use the same check, so show that it finds each kind of mark.
        Panel[] panels =
        [
            Plots.Points([1, 2, 3], [2, 5, 3]),
            Plots.Line([1, 2, 3], [2, 5, 3]),
            Plots.Line([1, 2], [3, 3]),
            Panel.Create(Mark.RangeX([1], [2], [5], caps: false)),
            Panel.Create(Mark.RangeY([1, 3], [2, 3], [5, 4], caps: true)),
            Panel.Create(Mark.RangeX([1, 3], [2, 3], [5, 4], caps: true)),
        ];
        foreach (var panel in panels)
        {
            AxisClearance.Check(Svg(Figure.Grid(1, 2, panel, panel)));
            AssertNotClear(panel.WithoutMargins());
        }

        // The caller names a reference rule, and its position still has to be clear.
        var points = Mark.Points(Column.Copy([1, 2]), Column.Copy([0, 5]));
        var ruled = Panel.Create(Mark.RuleY(0), points);
        AxisClearance.Check(Svg(Figure.Grid(1, 2, ruled, Panel.Create(points, Mark.RuleX(1)))), (0, 0), (1, 1));
        AssertNotClear(ruled);
        AssertNotClear(ruled, (0, 1));
        AssertNotClear(ruled, (0, 0), (1, 0));
        AssertNotClear(ruled.WithoutMargins(), (0, 0));
        AssertNotClear(Panel.Create(Mark.RuleY(0), Mark.RangeX([1], [2], [5], caps: false)).WithoutMargins(), (0, 0));

        static void AssertNotClear(Panel panel, params (int Panel, int Mark)[] rules) =>
            Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => AxisClearance.Check(Svg(Figure.Single(panel)), rules));
    }

    [Fact]
    public void ATableKeepsTheOriginalValues()
    {
        var prepared = Figure.Single(Panel.Create(Mark.RangeY([1, 3], [2, 3], [5, 4], caps: false))).Prepare(Token);

        AssertLimits("1.85", "5.15", prepared.Panels[0].Y);
        var table = prepared.GetTable("layer-1");
        Assert.Equal([1, 3], table.Values<int>("position"));
        Assert.Equal([2, 3], table.Values<int>("lower"));
        Assert.Equal([5, 4], table.Values<int>("upper"));
    }

    [Theory]
    [InlineData(new[] { 3, 5 }, "0", "5.25")]
    [InlineData(new[] { -3, 5 }, "-3.4", "5.4")]
    [InlineData(new[] { -3, -5 }, "-5.25", "0")]
    [InlineData(new[] { 0, 5 }, "0", "5.25")]
    public void BarsHaveNoMarginBeyondTheirBaseline(int[] heights, string start, string end)
    {
        AssertLimits(start, end, Y(Plots.Bars(["A", "B"], heights)));
        AssertLimits(start, end, Y(Plots.Bars(["A", "B"], heights).WithY(Axis.Linear().Reverse())));
    }

    [Fact]
    public void ABaselineCountsOnlyWhenItIsTheOutermostValue()
    {
        var bars = Mark.Bars(["A", "B"], [3, 5]);

        // A rule at −1 is further out than the baseline, and a rule at zero is not.
        AssertLimits("-1.3", "5.3", Y(Panel.Create(bars, Mark.RuleY(-1))));
        AssertLimits("0", "5.25", Y(Panel.Create(bars, Mark.RuleY(0))));
        AssertLimits("0", "5.25", Y(Panel.Create(Mark.RuleY(0), bars)));
    }

    [Fact]
    public void CountsHistogramsAndStacksStandOnTheirBaseline()
    {
        AssertLimits("0", "2.1", Y(Panel.Create(Mark.Counts(Column.Copy(["A", "A", "B"])))));

        var bars = Mark.Bars(["A"], [4]);
        AssertLimits("0", "8.4", Y(Panel.Create(bars, bars).WithBarLayout(BarLayout.Stacked)));

        // The edges of a histogram are not a baseline.
        var histogram = Prepare(Panel.Create(Mark.Histogram<int>([0, 1, 1, 3], Bins.Edges([0, 2, 4]), HistogramScale.Count)));
        AssertLimits("-0.2", "4.2", histogram.X);
        AssertLimits("0", "3.15", histogram.Y);
    }

    [Fact]
    public void AnAreaHasNoMarginBeyondItsBaseline()
    {
        AssertLimits("2", "8.3", Y(Plots.Area([0, 1], [3, 8], 2)));
        AssertLimits("2.7", "9", Y(Plots.Area([0, 1], [3, 8], 9)));
        AssertLimits("2.75", "8.25", Y(Plots.Area([0, 1], [3, 8], 5)));

        // Each layer has a baseline of its own. Only the outer one is an end of the axis.
        var areas = Panel.Create(Mark.Area([0, 1], [3, 8], 2), Mark.Area([0, 1], [3, 8], 1));
        AssertLimits("1", "8.35", Y(areas));
        AssertLimits("0.65", "8", Y(Panel.Create(Mark.Area([0, 1], [3, 4], 8), Mark.Line(Column.Copy([0, 1]), Column.Copy([1, 2])))));
    }

    [Fact]
    public void TheZeroOfAnEmpiricalDistributionIsNotABaseline()
    {
        // The line runs along zero and one, so it needs room at both.
        AssertLimits("-0.05", "1.05", Y(Panel.Create(Mark.Ecdf(Column.Copy([1, 2, 4])))));
    }

    [Fact]
    public void ALogarithmicAxisMeasuresTheMarginInDecades()
    {
        var prepared = Figure.Single(Plots.Points([1, 1000], [0, 1]).WithX(Axis.Log10())).Prepare(Token);

        // Three decades have a margin of 0.15 of a decade. The first limit is rounded to a millionth and the second to a thousandth,
        // because both the limit and its distance from the data keep six significant digits.
        var domain = prepared.Panels[0].X.Domain!;
        Assert.Equal(Math.Pow(10, -0.15), domain.Start.ToDouble(), 0.0000005);
        Assert.Equal(Math.Pow(10, 3.15), domain.End.ToDouble(), 0.0005);
        Assert.StartsWith("X (log10) from 0.707946 to 1412.538.", prepared.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void ASquareRootAxisMeasuresTheMarginInRootsAndStopsAtZero()
    {
        // The roots are 2 and 4, so the limits are the squares of 1.9 and 4.1.
        Assert.Equal("Y (square root) from 3.61 to 16.81.", RootLimits(4, 16));

        // The roots are 1 and 31. The margin of 1.5 would go below zero.
        Assert.Equal("Y (square root) from 0 to 1056.25.", RootLimits(1, 961));
        Assert.Equal("Y (square root) from 0 to 110.25.", RootLimits(0, 100));

        // The roots are 1 and 21, and the margin of 1 ends exactly at zero.
        Assert.Equal("Y (square root) from 0 to 484.", RootLimits(1, 441));

        static string RootLimits(int start, int end) =>
            Text(Plots.Points([0, 1], [start, end]).WithY(Axis.SquareRoot()), 'Y');
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NonlinearLimitsAreOutsideTheDataHoweverNarrowOrWide(bool isRoot)
    {
        var axis = isRoot ? Axis.SquareRoot() : Axis.Log10();
        (double Start, double End)[] cases =
        [
            (1, Math.BitIncrement(1.0)), (1e300, Math.BitIncrement(1e300)), (double.Epsilon, 2 * double.Epsilon),
            (double.Epsilon, double.MaxValue), (1, 1.000001), (Math.BitDecrement(double.MaxValue), double.MaxValue), (123.456, 789.012),
        ];
        Assert.All(cases, item =>
        {
            var domain = Prepare(Plots.Points([item.Start, item.End], [0, 1]).WithX(axis)).X.Domain!;
            var (start, end) = (ExactNumber.FromDouble(item.Start), ExactNumber.FromDouble(item.End));
            Assert.True(domain.Start.CompareTo(start) < 0, $"{domain.Start} is not below {item.Start:R}.");
            Assert.True(domain.End.CompareTo(end) > 0, $"{domain.End} is not above {item.End:R}.");
            Assert.True(domain.Start.Sign > (isRoot ? -1 : 0));
        });
    }

    [Fact]
    public void ANonlinearMarginTakesItsShareOfTheDrawnAxis()
    {
        var random = new Philox(1228);
        for (var i = 0; i < 200; i++)
        {
            var isRoot = random.NextInt32(2) == 0;
            var start = Math.Pow(10, (random.NextDouble() * 20) - 10);
            var end = start * (1 + Math.Pow(10, (random.NextDouble() * 12) - 6));
            var panel = Prepare(Plots.Points([start, end], [0, 1]).WithX(isRoot ? Axis.SquareRoot() : Axis.Log10()));
            var domain = panel.X.Domain!;
            var scale = new NonlinearScale(new(ExactNumber.FromDouble(start), ExactNumber.FromDouble(end)), isRoot ? ScaleKind.SquareRoot : ScaleKind.Log10);

            // Rounding to six digits moves the margin by at most one part in 100,000 or so.
            Assert.Equal(1.05, scale.Share(domain.End), 1e-6);
            if (domain.Start.IsZero)
            {
                Assert.True(isRoot && scale.Share(domain.Start) >= -0.05);
            }
            else
            {
                Assert.Equal(-0.05, scale.Share(domain.Start), 1e-6);
            }
        }
    }

    [Fact]
    public void AUtcAxisKeepsAnExactMarginInsideTheCalendar()
    {
        var start = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
        Assert.Equal(
            "X (UTC) from 2023-12-31T00:00:00.0000000Z to 2024-01-22T00:00:00.0000000Z.",
            Text(Plots.Points([start, start.AddDays(20)], [0, 1]).WithX(Axis.Utc())));

        // The margin of one tick is a twentieth of a tick. The limit keeps it, although the summary cannot show it.
        var near = Prepare(Plots.Points([start, start.AddTicks(1)], [0, 1]).WithX(Axis.Utc())).X.Domain!;
        Assert.Equal(ExactNumber.FromInteger(start.Ticks) - ExactNumber.FromDecimal(0.05m), near.Start);
        Assert.Equal(ExactNumber.FromInteger(start.Ticks) + ExactNumber.FromDecimal(1.05m), near.End);

        var all = Prepare(Plots.Points([DateTimeOffset.MinValue, DateTimeOffset.MaxValue], [0, 1]).WithX(Axis.Utc())).X.Domain!;
        Assert.Equal(ExactNumber.FromInteger(0), all.Start);
        Assert.Equal(ExactNumber.FromInteger(DateTime.MaxValue.Ticks), all.End);
    }

    [Fact]
    public void EveryTickOnAUtcAxisIsBetweenItsLimits()
    {
        // The limits fall between two ticks of the clock, so a tick must not round out of the axis.
        var start = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
        for (var width = 1; width <= 30; width++)
        {
            var domain = Prepare(Plots.Points([start, start.AddTicks(width)], [0, 1]).WithX(Axis.Utc())).X.Domain!;
            var choices = UtcTicks.Choices(domain, 5, CultureInfo.InvariantCulture).ToArray();
            Assert.NotEmpty(choices);
            Assert.All(choices.SelectMany(ticks => ticks), tick => Assert.InRange(tick.Fraction, 0, 1));
        }
    }

    [Fact]
    public void OneValueKeepsItsOwnRule()
    {
        AssertLimits("4", "6", Prepare(Plots.Points([5], [1])).X);
        AssertLimits("4", "6", Prepare(Plots.Points([5], [1]).WithX(Axis.Linear().WithMargin(0.5))).X);

        // Bars of height zero have a baseline and nothing else.
        AssertLimits("-1", "1", Y(Plots.Bars(["A"], [0])));
    }

    [Fact]
    public void ASharedAxisAddsTheMarginOnceToTheDataOfAllPanels()
    {
        var first = Plots.Points([0, 2], [1, 2]);
        var second = Plots.Points([1, 4], [1, 2]);

        Assert.All(Share(first, second), panel => AssertLimits("-0.2", "4.2", panel.X));

        // The zero of the bars is outermost in the first pair. In the second, the points go below it.
        var bars = Plots.Bars(["A"], [4]);
        Assert.All(ShareY(bars, Plots.Points([1, 2], [1, 3])), panel => AssertLimits("0", "4.2", panel.Y));
        Assert.All(ShareY(bars, Plots.Points([1, 2], [-1, 3])), panel => AssertLimits("-1.25", "4.25", panel.Y));

        static ImmutableArray<PreparedPanel> ShareY(Panel left, Panel right) =>
            Figure.Grid(1, 2, left, right).WithSharedY().Prepare().Panels;
    }

    [Fact]
    public void PanelsThatShareAnAxisAgreeOnItsMargin()
    {
        var first = Plots.Points([0, 2], [1, 2]);
        var second = Plots.Points([1, 4], [1, 2]);
        var wide = second.WithX(Axis.Linear().WithMargin(0.25));

        // One panel can set the margin for the others, in either order. An empty panel can too.
        Assert.All(Share(first, wide), panel => AssertLimits("-1", "5", panel.X));
        Assert.All(Share(wide, first), panel => AssertLimits("-1", "5", panel.X));
        Assert.All(Share(wide, first.WithX(Axis.Linear().WithMargin(0.25))), panel => AssertLimits("-1", "5", panel.X));
        Assert.All(
            Share(Panel.Create().WithX(Axis.Linear().WithMargin(0)), first, second), panel => AssertLimits("0", "4", panel.X));

        // Two different margins have no answer.
        var grid = Figure.Grid(1, 2, wide, first.WithX(Axis.Linear().WithMargin(0.05))).WithSharedX();
        Assert.False(grid.TryPrepare(out _, out var diagnostics));
        var fault = Assert.Single(diagnostics);
        Assert.Equal((PlotDiagnosticCode.InvalidData, "panel-2", "x"), (fault.Code, fault.Panel, fault.Channel));
        Assert.Contains("the same margin", fault.Message, StringComparison.Ordinal);

        // Fixed limits make every margin irrelevant.
        var limits = first.WithX(Axis.Linear(new Range<int>(0, 3)));
        Assert.All(
            Share(limits, wide, first.WithX(Axis.Linear().WithMargin(0.05))), panel => AssertLimits("0", "3", panel.X));
    }

    [Theory]
    [InlineData(0, "1", "3")]
    [InlineData(0.05, "0.9", "3.1")]
    [InlineData(0.1, "0.8", "3.2")]
    [InlineData(1, "-1", "5")]
    public void ACallerCanChooseTheMargin(double margin, string start, string end)
    {
        var panel = Plots.Points([1, 2, 3], [2, 5, 3]);

        AssertLimits(start, end, Prepare(panel.WithX(Axis.Linear().WithMargin(margin))).X);

        // It survives the other settings, in either order.
        AssertLimits(start, end, Prepare(panel.WithX(Axis.Linear().WithMargin(margin).Reverse().WithTitle("Dose"))).X);
        AssertLimits(start, end, Prepare(panel.WithX(Axis.Linear().WithTitle("Dose").Reverse().WithMargin(margin))).X);
    }

    [Fact]
    public void AMarginDoesNotChangeFixedLimitsOrCategories()
    {
        var panel = Plots.Bars(["A", "B"], [3, 5]).WithY(Axis.Linear(new Range<int>(0, 4)));

        var changed = panel.WithX(Axis.Category().WithMargin(0.5)).WithY(Axis.Linear(new Range<int>(0, 4)).WithMargin(0.5));

        Assert.Equal(Digest(Figure.Single(panel)), Digest(Figure.Single(changed)));
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(-double.Epsilon)]
    [InlineData(1.0000000000000002)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void AMarginIsAShareFromZeroToOne(double margin)
    {
        Assert.Throws<ArgumentOutOfRangeException>(nameof(margin), () => Axis.Linear().WithMargin(margin));
    }

    [Fact]
    public void TheMarginIsPartOfTheAxis()
    {
        var axis = Axis.Linear().WithMargin(0.1);

        AssertSame(axis, Axis.Linear().WithMargin(0.2).WithMargin(0.1));
        AssertSame(axis.WithTitle("Dose").Reverse(), Axis.Linear().WithTitle("Dose").Reverse().WithMargin(0.1));
        AssertSame(axis.WithMargin(0), axis.WithMargin(-0.0));
        Assert.NotEqual(axis, Axis.Linear().WithMargin(0.2));
        Assert.NotEqual(axis, Axis.Linear());

        // A setting of the default is still a setting: panels that share an axis must agree on it.
        Assert.NotEqual(Axis.Linear(), Axis.Linear().WithMargin(0.05));
        Assert.NotEqual(Plots.Points([1], [2]).WithX(axis), Plots.Points([1], [2]).WithX(Axis.Linear()));

        static void AssertSame(Axis expected, Axis actual)
        {
            Assert.Equal(expected, actual);
            Assert.Equal(expected.GetHashCode(), actual.GetHashCode());
        }
    }

    [Fact]
    public void ALimitFromADoubleStillHasItsShortestText()
    {
        // The margin of a range from 0.1 to 0.3 is 0.01, and neither limit is exactly a double.
        Assert.Equal("X from 0.09000000000000001 to 0.31.", Text(Plots.Points([0.1, 0.3], [0, 1])));
        Assert.Equal("X from 0.09 to 0.31.", Text(Plots.Points([0.1m, 0.3m], [0, 1])));

        // Both limits depend on both values, so one double is enough.
        var mixed = Panel.Create(
            Mark.Points(Column.Copy([1]), Column.Copy([0])), Mark.Points(Column.Copy([1.2]), Column.Copy([0])));
        Assert.Equal("X from 0.99 to 1.21.", Text(mixed));
    }

    [Fact]
    public void AMarginCountsAsItsShortestText()
    {
        Assert.Equal(ExactNumber.FromDecimal(0.05m), ExactNumber.FromShortestText(0.05));
        Assert.Equal(ExactNumber.FromInteger(0), ExactNumber.FromShortestText(-0.0));
        Assert.Equal(ExactNumber.FromInteger(1), ExactNumber.FromShortestText(1));
        Assert.Equal(ExactNumber.PowerOfTen(-300), ExactNumber.FromShortestText(1e-300));
        Assert.Equal(ExactNumber.FromInteger(5) * ExactNumber.PowerOfTen(-324), ExactNumber.FromShortestText(double.Epsilon));
        var random = new Philox(5);
        for (var i = 0; i < 1000; i++)
        {
            var value = Math.ScaleB(random.NextDouble(), -random.NextInt32(1000));
            Assert.Equal(value, ExactNumber.FromShortestText(value).ToDouble());
        }
    }

    [Fact]
    public void BothLanguagesDrawTheSameMargins()
    {
        var csharp = Figure.Single(
            Plots.Points([1, 2, 3], [2, 5, 3]).WithX(Axis.Linear().WithMargin(0.1)).WithY(Axis.Log10().WithMargin(0)));
        var panel = FSharp.Panel.withX(FSharp.Axis.withMargin(0.1, FSharp.Axis.linear), FSharp.Plots.points([1, 2, 3], [2, 5, 3]));
        var fsharp = FSharp.Figure.single(FSharp.Panel.withY(FSharp.Axis.withMargin(0, FSharp.Axis.log10), panel));

        Assert.Equal(csharp, fsharp);
        var (first, second) = (csharp.Prepare(Token), fsharp.Prepare(Token));
        Assert.StartsWith("X from 0.8 to 3.2. Y (log10) from 2 to 5.", first.Summary, StringComparison.Ordinal);
        Assert.Equal(first.Summary, second.Summary);
        Assert.Equal(TableEmitter.Write(first), TableEmitter.Write(second));
        Assert.Equal(Digest(csharp), Digest(fsharp));
    }

    private static void AssertDigests(Dictionary<string, string> expected, IEnumerable<(string Name, Figure Figure)> figures)
    {
        Assert.Equal(expected, figures.ToDictionary(item => item.Name, item => Digest(item.Figure)));
    }

    private static string Digest(Figure figure)
    {
        using var stream = new MemoryStream();
        figure.WriteSvg(stream);
        return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }

    private static string Svg(Figure figure)
    {
        using var stream = new MemoryStream();
        figure.WriteSvg(stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static ImmutableArray<PreparedPanel> Share(params Panel[] panels) =>
        Figure.Grid(1, panels.Length, panels).WithSharedX().Prepare().Panels;

    private static PreparedPanel Prepare(Panel panel) => Assert.Single(Figure.Single(panel).Prepare().Panels);

    private static PreparedScale Y(Panel panel) => Prepare(panel).Y;

    /// <summary>Returns the sentence of the summary about one axis.</summary>
    private static string Text(Panel panel, char axis = 'X')
    {
        var summary = Figure.Single(panel).Prepare().Summary;
        var start = summary.IndexOf(axis, StringComparison.Ordinal);
        return summary[start..(summary.IndexOf(". ", start, StringComparison.Ordinal) + 1)];
    }

    private static void AssertLimits(string start, string end, PreparedScale scale)
    {
        Assert.Equal((start, end), ($"{scale.Domain?.Start}", $"{scale.Domain?.End}"));
    }
}
