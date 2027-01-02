// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;

namespace Axiotypic.Plot.Tests;

public class PreparationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly int[] _x = [0, 1, 10];
    private static readonly double[] _y = [10, -7, 22];

    // The true answers. The fit itself rounds them.
    private static readonly LinearRegressionResult _fit =
        LinearRegression.Fit<int, double>([0, 1, 10], [10, -7, 22]) with { Slope = 2, Intercept = 1 };

    [Fact]
    public void ATextColumnOnALinearAxisNamesTheAxisTheLayerAndTheTypes()
    {
        var text = Mark.Points(Column.Copy(_x), Column.Copy(["low", "mid", "high"])).WithKey("dose");

        AssertFaults(
            Panel.Create(text).WithY(Axis.Linear()),
            new Fault(PlotDiagnosticCode.AxisTypeMismatch, "dose", "y", null,
                "The y axis of panel 'panel-1' is linear, but layer 'dose' has String values in its y channel. " +
                "A linear axis takes only number types, such as Int32, Double and Decimal."));
        AssertFaults(
            Panel.Create(text).WithY(Axis.Linear(new Range<int>(0, 9))),
            new Fault(PlotDiagnosticCode.AxisTypeMismatch, "dose", "y", null,
                "The y axis of panel 'panel-1' is linear with Int32 limits, but layer 'dose' has String values in its y channel. " +
                "A linear axis takes only number types, such as Int32, Double and Decimal."));
        AssertFaults(
            Panel.Create(text),
            new Fault(PlotDiagnosticCode.AxisTypeMismatch, "dose", "y", null,
                "The y axis of panel 'panel-1' is not set, so it is linear, but layer 'dose' has String values in its y channel. " +
                "A linear axis takes only number types, such as Int32, Double and Decimal."));
    }

    [Fact]
    public void EveryFaultIsReportedInTheOrderOfTheFigure()
    {
        var text = Mark.Points(Column.Copy(["a", "b"]), Column.Copy([1.0, double.PositiveInfinity]));
        var infinite = Mark.Line(
            Column.Copy([double.NegativeInfinity, 1]), Column.Copy([float.PositiveInfinity, float.NegativeInfinity]));
        var badFit = Mark.FittedLine(_fit with { Slope = double.NaN }, new Range<DateTime64>(default, new DateTime64(5)));
        var figure = Panel.Create(text.WithKey("text"), infinite.WithKey("infinite"), badFit.WithKey("fit"))
            .WithX(Axis.Linear(new Range<char>('a', 'z')))
            .WithY(Axis.Linear(new Range<int>(3, 3)));

        AssertFaults(
            figure,
            new Fault(PlotDiagnosticCode.AxisTypeMismatch, null, "x", null, "The x axis of panel 'panel-1' has Char limits."),
            new Fault(PlotDiagnosticCode.InvalidData, null, "y", null, "The y axis of panel 'panel-1' starts and ends at 3."),
            new Fault(PlotDiagnosticCode.AxisTypeMismatch, "text", "x", null, "The x axis of panel 'panel-1' is linear with Char limits"),
            new Fault(PlotDiagnosticCode.InvalidData, "text", "y", 1, "Layer 'text' has an infinite value in row 1 of its y channel."),
            new Fault(PlotDiagnosticCode.InvalidData, "infinite", "x", 0, "Layer 'infinite' has an infinite value in row 0 of its x channel."),
            new Fault(PlotDiagnosticCode.InvalidData, "infinite", "y", 0, "Layer 'infinite' has an infinite value in row 0 of its y channel."),
            new Fault(PlotDiagnosticCode.InvalidData, "infinite", "y", 1, "Layer 'infinite' has an infinite value in row 1 of its y channel."),
            new Fault(PlotDiagnosticCode.AxisTypeMismatch, "fit", "x", null, "The x axis of panel 'panel-1' is linear with Char limits"),
            new Fault(PlotDiagnosticCode.InvalidData, "fit", "y", null,
                "The fit of layer 'fit' has the slope NaN and the intercept 1. Both must be finite."));
    }

    [Fact]
    public void PrepareThrowsTheSameFaultsThatTryPrepareReturns()
    {
        var figure = Figure.Single(Plots.Points(["a"], [double.PositiveInfinity]));

        var error = Assert.Throws<PlotException>(figure.Prepare);
        Assert.False(figure.TryPrepare(out var prepared, out var diagnostics));

        Assert.Null(prepared);
        Assert.Equal([PlotDiagnosticCode.AxisTypeMismatch, PlotDiagnosticCode.InvalidData], diagnostics.Select(item => item.Code));
        Assert.Equal(diagnostics.Select(Read), error.Diagnostics.Select(Read));
        Assert.Equal(
            string.Join(Environment.NewLine, ["The figure has 2 problems.", .. diagnostics.Select(item => $"- {item.Message}")]),
            error.Message);

        var one = Assert.Throws<PlotException>(Figure.Single(Plots.Points(["a"], [1])).Prepare);
        Assert.Equal(Assert.Single(one.Diagnostics).Message, one.Message);
    }

    [Fact]
    public void ALongListOfFaultsKeepsAShortMessage()
    {
        var y = Enumerable.Repeat(double.NegativeInfinity, 25).ToArray();

        var error = Assert.Throws<PlotException>(Figure.Single(Plots.Line(Enumerable.Range(0, 25).ToArray(), y)).Prepare);

        Assert.Equal(Enumerable.Range(0, 25), error.Diagnostics.Select(item => item.Row!.Value));
        Assert.Equal(12, error.Message.Split(Environment.NewLine).Length);
        Assert.EndsWith("- 15 more, in Diagnostics.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SuccessGivesAFigureAndNoDiagnostics()
    {
        Assert.True(Figure.Single(Plots.Points(_x, _y)).TryPrepare(out var prepared, out var diagnostics));

        Assert.NotNull(prepared);
        Assert.False(diagnostics.IsDefault);
        Assert.Empty(diagnostics);
    }

    [Fact]
    public void EveryTypeThatIsNotANumberIsRejected()
    {
        AssertRejected("DateOnly", new DateOnly(2026, 12, 23));
        AssertRejected("DateTimeOffset", DateTimeOffset.UnixEpoch);
        AssertRejected("DateTime64", default(DateTime64));
        AssertRejected("Char", 'a');
        AssertRejected("Boolean", true);
        AssertRejected("MarkKind", MarkKind.Line);
        AssertRejected("Complex", Complex.One);
        AssertRejected("KeyValuePair<Int32, String>", KeyValuePair.Create(1, "a"));

        // The type is wrong even when there is no value to place.
        Assert.False(Figure.Single(Plots.Points(Array.Empty<string>(), _y[..0])).TryPrepare(out _, out _));

        static void AssertRejected<T>(string name, T value)
            where T : notnull
        {
            AssertFaults(
                Plots.Points([value], [1]),
                new Fault(PlotDiagnosticCode.AxisTypeMismatch, "layer-1", "x", null,
                    $"The x axis of panel 'panel-1' is not set, so it is linear, but layer 'layer-1' has {name} values"));
        }
    }

    [Fact]
    public void CategoryCodesAreNotAmounts()
    {
        var stages = new Series<int>([70, 40]).WithCategories(CategorySet.CreateOrdered(40, 10, 70));
        var column = Column.FromSeries(stages);

        AssertFaults(
            Panel.Create(Mark.Points(column, Column.Copy([1, 2]))).WithX(Axis.Linear()),
            new Fault(PlotDiagnosticCode.AxisTypeMismatch, "layer-1", "x", null,
                "The x axis of panel 'panel-1' is linear, but layer 'layer-1' has categories of type Int32 in its x channel."));

        // A copy of the values alone is a column of numbers.
        AssertDomain("38.5", "71.5", Prepare(Plots.Points(column.Values.ToArray(), [1, 2])).X);
    }

    [Fact]
    public void ARuleOnACategoryAxisIsReportedOnce()
    {
        AssertFaults(
            Panel.Create(Mark.RuleX("a")).WithX(Axis.Category()),
            new Fault(PlotDiagnosticCode.AxisTypeMismatch, "layer-1", "x", null, "A numeric layer needs a numeric axis."));
    }

    [Fact]
    public void AnInfiniteCategoryIsReportedToo()
    {
        var x = new Series<double>([0, double.PositiveInfinity, double.PositiveInfinity])
            .WithCategories(CategorySet.CreateOrdered(0, double.PositiveInfinity));

        // The last row has no y, so nothing reads its x.
        AssertFaults(
            Panel.Create(Mark.Points(Column.FromSeries(x), Column.Copy([0, 1, double.NaN]))),
            new Fault(PlotDiagnosticCode.InvalidData, "layer-1", "x", 1,
                "Layer 'layer-1' has an infinite value in row 1 of its x channel."));
    }

    [Fact]
    public void ALongKeyIsShortInEveryMessage()
    {
        // The pairs start at an odd position, so a cut at an even one would split a pair.
        var key = "a" + string.Concat(Enumerable.Repeat("😀", 2000));
        var infinite = Enumerable.Repeat(double.PositiveInfinity, 100).ToArray();
        var figure = Panel.Create(
            Mark.Points(Column.Copy(infinite), Column.Copy(Enumerable.Repeat("a", 100).ToArray())).WithKey(key));
        var badFit = Panel.Create(Mark.FittedLine(_fit with { Slope = double.NaN }, new Range<int>(0, 1)).WithKey(key));
        var steepFit = Panel.Create(Mark.FittedLine(_fit with { Slope = double.MaxValue }, new Range<int>(0, 2)).WithKey(key));

        AssertShort(101, figure);
        AssertShort(1, badFit);
        AssertShort(1, steepFit);

        // A key of the greatest length is whole.
        var whole = new string('k', 64);
        AssertFaults(
            Panel.Create(Mark.Points(Column.Copy([double.PositiveInfinity]), Column.Copy([1])).WithKey(whole)),
            new Fault(PlotDiagnosticCode.InvalidData, whole, "x", 0, $"Layer '{whole}' has"));

        void AssertShort(int count, Panel panel)
        {
            Assert.False(Figure.Single(panel).TryPrepare(out _, out var diagnostics));
            Assert.Equal(count, diagnostics.Length);
            Assert.All(diagnostics, diagnostic =>
            {
                Assert.Same(key, diagnostic.Layer);
                Assert.InRange(diagnostic.Message.Length, 1, 400);
                Assert.Contains("😀...'", diagnostic.Message, StringComparison.Ordinal);
            });
        }
    }

    [Fact]
    public void AMissingValueLeavesItsRowOutOfTheLimitsAndBreaksTheLine()
    {
        // Row 1 has no y and row 4 has no x. The other value of each row would change the limits.
        double[] x = [0, 900, 2, 3, double.NaN, 5];
        double[] y = [1, double.NaN, 3, 2, 900, 4];

        var panel = Prepare(Plots.Line(x, y));

        AssertDomain("-0.25", "5.25", panel.X);
        AssertDomain("0.85", "4.15", panel.Y);
        Assert.Equal([new RowRun(0, 1), new RowRun(2, 2), new RowRun(5, 1)], panel.Layers[0].Runs);
        Assert.Equal(panel.Layers[0].Runs, Prepare(Plots.Points(x, y)).Layers[0].Runs);

        // The row is missing, so nothing reads the infinite value beside it.
        Assert.Equal([new RowRun(1, 1)], Prepare(Plots.Line([double.NaN, 1], [double.PositiveInfinity, 2])).Layers[0].Runs);
    }

    [Fact]
    public void NoDataGivesNoLimits()
    {
        Panel[] panels =
        [
            Panel.Create(),
            Plots.Points(Array.Empty<int>(), Array.Empty<double>()),
            Plots.Line([1, 2], [double.NaN, double.NaN]),
        ];

        Assert.All(panels, panel =>
        {
            var empty = Prepare(panel);
            Assert.Null(empty.X.Domain);
            Assert.Null(empty.Y.Domain);
            Assert.Equal(panel.Layers.Length, empty.Layers.Length);
            Assert.All(empty.Layers, layer => Assert.Empty(layer.Runs));

            // Limits that the caller gave stay.
            var limited = Prepare(panel.WithX(Axis.Linear(new Range<int>(0, 10))));
            AssertDomain("0", "10", limited.X);
            Assert.Null(limited.Y.Domain);
        });

        // An empty layer does not change the limits of the others.
        AssertDomain("-0.5", "10.5", Prepare(panels[1].Add(Mark.Points(Column.Copy(_x), Column.Copy(_y)))).X);
    }

    [Fact]
    public void OneDistinctValueGetsLimitsOnEachSide()
    {
        AssertConstant("4", "6", 5);
        AssertConstant("-1", "1", 0);
        AssertConstant("-1", "1", 0.0);
        AssertConstant("4.5", "5.5", 5.0);
        AssertConstant("-5.5", "-4.5", -5.0);
        AssertConstant("1.35", "1.65", 1.50m);
        AssertConstant("9007199254740992", "9007199254740994", (1L << 53) + 1);

        // One step past the type does not overflow.
        AssertConstant("9223372036854775806", "9223372036854775808", long.MaxValue);
        AssertConstant("71305346262837903834189555301.5", "87150978765690771352898345368.5", decimal.MaxValue);
        var tiny = Prepare(Plots.Points([double.Epsilon], [double.MaxValue]));
        Assert.True(tiny.X.Domain!.Start.CompareTo(tiny.X.Domain.End) < 0);
        Assert.True(tiny.Y.Domain!.Start.CompareTo(tiny.Y.Domain.End) < 0);

        // The step for integers needs every layer to hold integers.
        var mixed = Panel.Create(Mark.Points(Column.Copy([20]), Column.Copy([1])), Mark.Points(Column.Copy([20m]), Column.Copy([1])));
        AssertDomain("18", "22", Prepare(mixed).X);

        // Limits that the caller gave stay.
        AssertDomain("0", "10", Prepare(Plots.Points([5], [1]).WithX(Axis.Linear(new Range<int>(0, 10)))).X);

        static void AssertConstant<T>(string start, string end, T value)
            where T : notnull
        {
            AssertDomain(start, end, Prepare(Plots.Points([value, value], [1, 2])).X);
        }
    }

    [Fact]
    public void LimitsOfSeveralNumberTypesAreExact()
    {
        const long Limit = 1L << 53;
        var panel = Panel.Create(
            Mark.Points(Column.Copy([(double)Limit]), Column.Copy([0.1])),
            Mark.Points(Column.Copy([Limit + 1]), Column.Copy([0.1m]))).WithoutMargins();

        // As doubles, each pair would be a single value.
        AssertDomain("9007199254740992", "9007199254740993", Prepare(panel).X);
        AssertDomain("0.1", "0.1000000000000000055511151231257827021181583404541015625", Prepare(panel).Y);

        // The order of the layers makes no difference.
        AssertDomain("9007199254740992", "9007199254740993", Prepare(Panel.Create([.. panel.Layers.Reverse()]).WithoutMargins()).X);
    }

    [Fact]
    public void ValuesKeepTheirTypeAndStorage()
    {
        var x = Column.Copy([decimal.MaxValue, 0.0000000000000000000000000001m]);
        var y = Column.Copy([ulong.MaxValue, 1UL]);

        var channels = Prepare(Plots.Points(x, y)).Layers[0].Channels;

        Assert.Equal(["x", "y"], channels.Select(channel => channel.Name));
        Assert.Same(x, Assert.IsType<PreparedColumn<decimal>>(channels[0]).Values);
        Assert.Same(y, Assert.IsType<PreparedColumn<ulong>>(channels[1]).Values);
    }

    [Fact]
    public void FixedLimitsDoNotFollowTheData()
    {
        var panel = Plots.Points(_x, _y).WithX(Axis.Linear(new Range<decimal>(0.5m, 2)).WithTitle("Dose"));

        // The y limits still come from every row, so changing the view of x does not move the data.
        AssertDomain("0.5", "2", Prepare(panel).X);
        AssertDomain("-8.45", "23.45", Prepare(panel).Y);
        Assert.Equal("Dose", Prepare(panel).X.Title);
        Assert.Null(Prepare(panel).Y.Title);
    }

    [Fact]
    public void AFittedLineAgreesWithTheFit()
    {
        // Slope and intercept go through one rounding, as in the fused multiply-add of Predict, so the bits are equal
        // unless the result is zero.
        var random = new Philox(122);
        for (var i = 0; i < 500; i++)
        {
            var fit = _fit with { Slope = random.NextDouble() - 0.5, Intercept = (random.NextDouble() - 0.5) * 100 };
            var end = random.NextDouble() * 1000;

            var y = Prepare(Panel.Create(Mark.FittedLine(fit, new Range<double>(-end, end)))).Layers[0].Channels[1];

            Assert.Equal([fit.Predict(-end), fit.Predict(end)], Assert.IsType<PreparedColumn<double>>(y).Values.Values);
            Assert.Equal([fit.Intercept, fit.Slope], ReadTable(Panel.Create(Mark.FittedLine(fit, new Range<int>(0, 1)))));
        }
    }

    [Fact]
    public void AFittedLineHasNoNegativeZero()
    {
        var fit = _fit with { Slope = -1, Intercept = -0.0 };

        var y = Prepare(Panel.Create(Mark.FittedLine(fit, new Range<double>(0, 1)))).Layers[0].Channels[1];

        Assert.True(double.IsNegative(fit.Predict(0)));
        Assert.False(double.IsNegative(Assert.IsType<PreparedColumn<double>>(y).Values.Values[0]));
    }

    [Fact]
    public void AFittedLineUsesTheExactLimit()
    {
        // As a double, the limit 2⁵³ + 1 becomes 2⁵³ and the line would end at 0.
        var fit = _fit with { Slope = 1, Intercept = -(double)(1L << 53) };
        var line = Mark.FittedLine(fit, new Range<long>(1L << 53, (1L << 53) + 1));

        var y = Assert.IsType<PreparedColumn<double>>(Prepare(Panel.Create(line)).Layers[0].Channels[1]);

        Assert.Equal([0.0, 1.0], y.Values.Values);
        Assert.Equal(0, fit.Predict((1L << 53) + 1));
    }

    [Fact]
    public void AFittedLineCountsForBothLimits()
    {
        var panel = Prepare(Plots.Points([1], [2]).Add(Mark.FittedLine(_fit, new Range<int>(-5, 40))));

        AssertDomain("-7.25", "42.25", panel.X);
        AssertDomain("-13.5", "85.5", panel.Y);
    }

    [Fact]
    public void AFitWithNoFiniteLineIsReported()
    {
        AssertFaults(
            Panel.Create(Mark.FittedLine(_fit with { Intercept = double.NegativeInfinity }, new Range<int>(0, 1)).WithKey("fit")),
            new Fault(PlotDiagnosticCode.InvalidData, "fit", "y", null,
                "The fit of layer 'fit' has the slope 2 and the intercept -Infinity. Both must be finite."));
        AssertFaults(
            Panel.Create(Mark.FittedLine(_fit with { Slope = double.MaxValue }, new Range<int>(0, 2)).WithKey("fit")),
            new Fault(PlotDiagnosticCode.InvalidData, "fit", "y", null,
                "The fitted line of layer 'fit' reaches a value that is too large for a Double."));
    }

    [Fact]
    public void ATableIsFoundByTheKeyOfItsLayer()
    {
        var line = Mark.FittedLine(_fit, new Range<int>(0, 10));
        var prepared = Figure.Single(Plots.Points(_x, _y).Add(line.WithKey("fit")).Add(line.WithKey("again"))).Prepare(Token);

        Assert.Same(prepared.Panels[0].Layers[1].Table, prepared.GetTable("fit"));
        Assert.Equal(["intercept", "slope"], prepared.GetTable("fit").Columns.Select(column => column.Name));

        Assert.Throws<ArgumentNullException>("key", () => prepared.GetTable(null!));
        AssertMessage("The figure has no layer with the key 'Fit'. The layers with a table are 'fit', 'again'.", prepared, "Fit");
        AssertMessage(
            "The layer 'layer-1' draws the values that it was given, so it has no table. The layers with a table are 'fit', 'again'.",
            prepared,
            "layer-1");
        AssertMessage(
            "The figure has no layer with the key 'fit'. No layer has a table.", Figure.Single(Panel.Create()).Prepare(Token), "fit");

        static void AssertMessage(string expected, PreparedFigure prepared, string wanted)
        {
            var error = Assert.Throws<ArgumentException>("key", () => prepared.GetTable(wanted));
            Assert.StartsWith(expected, error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void PreparingAgainGivesTheSameTextAndLeavesTheFigureAlone()
    {
        var figure = Figure.Single(Plots.Points(_x, _y).Add(Mark.FittedLine(_fit, new Range<int>(0, 10))));
        var same = Figure.Single(Plots.Points(_x, _y).Add(Mark.FittedLine(_fit, new Range<int>(0, 10))));

        Assert.Equal(TableEmitter.Write(figure.Prepare(Token)), TableEmitter.Write(figure.Prepare(Token)));
        Assert.Equal(same, figure);
    }

    private static IEnumerable<double> ReadTable(Panel panel)
    {
        return Figure.Single(panel).Prepare().GetTable("layer-1").Columns
            .Select(column => Assert.Single(Assert.IsType<PreparedColumn<double>>(column).Values.Values));
    }

    private static PreparedPanel Prepare(Panel panel)
    {
        return Assert.Single(Figure.Single(panel).Prepare().Panels);
    }

    private static void AssertDomain(string start, string end, PreparedScale scale)
    {
        Assert.Equal((start, end), ($"{scale.Domain?.Start}", $"{scale.Domain?.End}"));
    }

    private static Fault Read(PlotDiagnostic diagnostic)
    {
        Assert.Equal("panel-1", diagnostic.Panel);
        return new(diagnostic.Code, diagnostic.Layer, diagnostic.Channel, diagnostic.Row, diagnostic.Message);
    }

    // The expected message can leave out the end.
    private static void AssertFaults(Panel panel, params Fault[] expected)
    {
        Assert.False(Figure.Single(panel).TryPrepare(out _, out var diagnostics));
        var actual = diagnostics.Select(Read).ToArray();
        Assert.Equal(expected.Select(fault => fault with { Message = "" }), actual.Select(fault => fault with { Message = "" }));
        Assert.All(expected.Zip(actual), pair =>
            Assert.StartsWith(pair.First.Message, pair.Second.Message, StringComparison.Ordinal));
    }

    private sealed record Fault(PlotDiagnosticCode Code, string? Layer, string? Channel, int? Row, string Message);
}
