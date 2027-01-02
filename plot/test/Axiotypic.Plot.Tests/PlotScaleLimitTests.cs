// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Testing;

namespace Axiotypic.Plot.Tests;

public class PlotScaleLimitTests
{
    private const long Large = 9_007_199_254_740_992;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AnIntegerBeyondTheLimitIsOutsideAtTheSamePosition()
    {
        var axis = Axis.Linear(new Range<long>(0, Large));
        foreach (var direction in new[] { axis, axis.Reverse() })
        {
            var x = Draw(Plots.Points([0, Large, Large + 1], [0, 1, 2]).WithX(direction)).Panels[0].X!;
            Assert.Equal(x.ToPosition(Large), x.ToPosition(Large + 1));
            Assert.True(x.Contains(Large));
            Assert.False(x.Contains(Large + 1));
        }

        AssertDrawnInside(axis, [-1, 0, Large, Large + 1], [false, true, true, false]);
    }

    [Fact]
    public void TheNeighborsOfAFixedLimitAreClippedAsContainsSays()
    {
        bool[] expected = [false, true, true, true, true, false];
        double[] doubles =
        [
            Math.BitDecrement(0.1), 0.1, Math.BitIncrement(0.1), Math.BitDecrement(0.9), 0.9, Math.BitIncrement(0.9),
        ];
        var range = new Range<double>(0.1, 0.9);
        AssertDrawnInside(Axis.Linear(range), doubles, expected);
        AssertDrawnInside(Axis.Log10(range), doubles, expected);
        AssertDrawnInside(Axis.SquareRoot(range), doubles, expected);

        const decimal step = 0.0000000000000000000000000001m;
        decimal[] decimals = [1 - step, 1, 1 + step, 7 - step, 7, 7 + step];
        var wide = new Range<decimal>(1, 7);
        AssertDrawnInside(Axis.Linear(wide), decimals, expected);
        AssertDrawnInside(Axis.Log10(wide), decimals, expected);
        AssertDrawnInside(Axis.SquareRoot(wide), decimals, expected);
    }

    [Fact]
    public void TheSideOnANonlinearAxisNeedsNoExactArithmetic()
    {
        // No share of this square-root axis has a fast path, because it does not start at zero. The logarithm of a value this near
        // to the start has none either. The side of each value is still one comparison with each limit.
        var limits = new PreparedDomain(ExactNumber.FromInteger(1), ExactNumber.FromInteger(9));
        AssertAllocatesNothing(new(limits, 0, 1, ScaleKind.SquareRoot), 4.0);
        AssertAllocatesNothing(new(limits, 0, 1, ScaleKind.SquareRoot), 4.5m);
        AssertAllocatesNothing(new(limits, 0, 1, ScaleKind.Log10), Math.BitIncrement(1.0));
        AssertAllocatesNothing(new(limits, 0, 1, ScaleKind.Log10), 4.5m);

        static void AssertAllocatesNothing<T>(PlotScale scale, T value)
            where T : INumber<T>
        {
            // In a debug build the null check in Contains puts the number in an object, so measure the comparison alone.
            var reader = NumberReader.Find<T>()!;
            Assert.Equal(0, scale.SideOf(reader, value));
            var before = AllocationCounter.Start();
            _ = scale.SideOf(reader, value);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }
    }

    [Fact]
    public void AValueOfAnotherTypeIsComparedExactly()
    {
        // The doubles nearest to 0.1 and 0.9 are both slightly larger than the decimals.
        var axis = Axis.Linear(new Range<decimal>(0.1m, 0.9m));
        AssertDrawnInside(axis, [0.1, 0.9], [true, false]);
        AssertDrawnInside(axis, [0.1m, 0.9m], [true, true]);

        // A float has fewer digits. The one nearest to 0.1 is larger and the one nearest to 0.9 is smaller.
        AssertDrawnInside(axis, [0.1f, 0.9f], [true, true]);

        // The double nearest to 10^30 is larger by 19884624838656.
        var power = BigInteger.Pow(10, 30);
        AssertDrawnInside(Axis.Linear(new Range<double>(0, 1e30)), [power, power + 19884624838656, power + 19884624838657], [true, true, false]);
        AssertDrawnInside(Axis.Linear(new Range<long>(0, Large)), [new NaInt<long>(Large), new NaInt<long>(Large + 1)], [true, false]);
    }

    [Fact]
    public void InferredLimitsIncludeTheMargin()
    {
        // The default margin is a twentieth at each end, so the limits are exactly -0.05 and 1.05.
        var panel = Plots.Points([0.0, 1], [0, 1]);
        foreach (var x in BothDirections(panel))
        {
            AssertPlaced(x, [-0.05m, 1.05m, -0.0500000000000000000000000001m, 1.0500000000000000000000000001m], [true, true, false, false]);

            // The nearest doubles are both beyond the limits.
            AssertPlaced(x, [-0.05, Math.BitIncrement(-0.05), Math.BitDecrement(1.05), 1.05], [false, true, true, false]);
        }

        foreach (var x in BothDirections(panel.WithoutMargins()))
        {
            AssertPlaced(x, [-double.Epsilon, 0, 1, Math.BitIncrement(1.0)], [false, true, true, false]);
        }
    }

    [Fact]
    public void SharedLimitsComeFromEveryPanel()
    {
        // The second panel has no limits of its own, and takes those of the first.
        long[] values = [-1, 0, Large, Large + 1];
        bool[] expected = [false, true, true, false];
        var fixedPanel = Plots.Points([1L], [1]).WithX(Axis.Linear(new Range<long>(0, Large)));
        var layout = Draw(Figure.Grid(1, 2, fixedPanel, Plots.Points(values, [1, 1, 1, 1])).WithSharedX());
        AssertPlaced(layout.Panels[1].X!, values, expected);
        Assert.Equal([1, 2], DrawnRows(layout, "panel-2"));

        // Each panel supplies one of these limits.
        var inferred = Draw(Figure.Grid(1, 2, Plots.Points([0L, 5], [0, 1]).WithoutMargins(), Plots.Points([5, Large], [0, 1]).WithoutMargins())
            .WithSharedX());
        Assert.All(inferred.Panels, panel => AssertPlaced(panel.X!, values, expected));
    }

    [Fact]
    public void AZoomedViewHasItsOwnLimits()
    {
        var random = new Philox(2008);
        var values = Enumerable.Range(0, 500).Select(_ => random.NextDouble()).ToArray();
        var view = ViewState.Create(Figure.Single(Plots.Points(values, values)).Prepare(Token)).Apply(ViewAction.ZoomIn);
        var layout = Draw(view.VisibleFigure);
        var panel = layout.Panels[0];
        var inside = Enumerable.Range(0, values.Length).Where(row => panel.X!.Contains(values[row]) && panel.Y!.Contains(values[row])).ToArray();
        Assert.InRange(inside.Length, 1, values.Length - 1);
        Assert.Equal(inside, DrawnRows(layout));
    }

    [Fact]
    public void InstantsAreComparedToTheTick()
    {
        var start = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var end = start.AddYears(1000);
        DateTimeOffset[] values = [start.AddTicks(-1), start, end, end.AddTicks(1)];
        bool[] expected = [false, true, true, false];
        var axis = Axis.Utc(start, end);
        foreach (var direction in new[] { axis, axis.Reverse() })
        {
            var layout = Draw(Plots.Points(values, [1, 1, 1, 1]).WithX(direction));
            var x = layout.Panels[0].X!;
            Assert.Equal(x.ToPosition(values[2]), x.ToPosition(values[3]));
            Assert.Equal(expected, values.Select(x.Contains));
            Assert.Equal(expected, values.Select(value => x.Contains(value.UtcDateTime)));
            Assert.Equal(expected, values.Select(value => x.Contains(value.ToOffset(TimeSpan.FromHours(9)))));
            Assert.Equal([1, 2], DrawnRows(layout));

            // DateTime64 counts milliseconds.
            DateTime64[] milliseconds = [new(start.AddMilliseconds(-1)), new(start), new(end), new(end.AddMilliseconds(1))];
            Assert.Equal(expected, milliseconds.Select(x.Contains));
        }

        // A margin of a twentieth of ten ticks puts each limit halfway between two ticks.
        var inferred = Draw(Plots.Points([start, start.AddTicks(10)], [0, 1]).WithX(Axis.Utc())).Panels[0].X!;
        Assert.Equal(expected, new[] { -1, 0, 10, 11 }.Select(ticks => inferred.Contains(start.AddTicks(ticks))));
    }

    [Fact]
    public void AMissingOrInfiniteValueIsNeverInside()
    {
        AssertDrawnInside(Axis.Linear(new Range<int>(0, 10)), [5, double.NaN], [true, false]);
        var x = Draw(Plots.Points([0, 10], [0, 1])).Panels[0].X!;
        Assert.False(x.Contains(double.PositiveInfinity));
        Assert.False(x.Contains(float.NegativeInfinity));
        Assert.False(x.Contains(NaInt<int>.Na));
        Assert.False(x.Contains(NaFloat<double>.Na));
    }

    [Fact]
    public void AValueThatANonlinearAxisCannotPlaceIsOutside()
    {
        var panel = Plots.Points([1, 10], [0, 9]).WithX(Axis.Log10()).WithY(Axis.SquareRoot());
        var placed = Draw(panel).Panels[0];
        foreach (var value in new[] { 0, -5 })
        {
            Assert.False(placed.X!.Contains(value));
            Assert.Throws<ArgumentOutOfRangeException>("value", () => placed.X.ToPosition(value));
        }

        Assert.True(placed.Y!.Contains(0));
        Assert.True(placed.Y.Contains(-0.0));
        Assert.False(placed.Y.Contains(-double.Epsilon));
        Assert.False(placed.Y.Contains(-1m));
    }

    [Fact]
    public void ATypeThatTheAxisDoesNotTakeIsAnError()
    {
        var instant = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var number = Draw(Plots.Points([0, 10], [0, 1])).Panels[0].X!;
        Assert.Throws<ArgumentException>("value", () => number.Contains('a'));
        Assert.Throws<ArgumentException>("value", () => number.Contains(new DateTime64(instant)));
        Assert.Throws<InvalidOperationException>(() => number.Contains(instant));
        Assert.Throws<InvalidOperationException>(() => number.Contains(instant.UtcDateTime));

        var utc = Draw(Plots.Points([instant, instant.AddDays(1)], [0, 1]).WithX(Axis.Utc())).Panels[0].X!;
        Assert.Throws<ArgumentException>("value", () => utc.Contains(1));
        Assert.Throws<ArgumentException>("value", () => utc.Contains(double.NaN));
        Assert.Throws<ArgumentException>("value", () => utc.Contains(DateTime.SpecifyKind(instant.DateTime, DateTimeKind.Local)));
        Assert.Throws<ArgumentException>("value", () => utc.Contains(instant.DateTime));
    }

    [Fact]
    public void ACategoryReachesHalfAStepEitherSideOfItsIndex()
    {
        foreach (var x in BothDirections(Plots.Points(["a", "b", "c"], [1, 2, 3]).WithX(Axis.Category())))
        {
            AssertPlaced(x, [-1, 0, 1, 2, 3], [false, true, true, true, false]);
            AssertPlaced(x, [-0.5, 0.4, 2.5], [true, true, true]);
            AssertPlaced(x, [Math.BitDecrement(-0.5), Math.BitIncrement(2.5)], [false, false]);
        }
    }

    [Fact]
    public void TheKindIsTheOneThatTheDataOrTheCallerChose()
    {
        var instant = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var numbers = Plots.Points([1, 10], [1, 10]);
        Assert.Equal(AxisKind.Linear, KindOf(numbers));
        Assert.Equal(AxisKind.Log10, KindOf(numbers.WithX(Axis.Log10())));
        Assert.Equal(AxisKind.SquareRoot, KindOf(numbers.WithX(Axis.SquareRoot())));
        Assert.Equal(AxisKind.Utc, KindOf(Plots.Points([instant], [1]).WithX(Axis.Utc())));
        Assert.Equal(AxisKind.Category, KindOf(Panel.Create(Mark.Bars(["a", "b"], [1, 2]))));

        // Ordered categories make no difference to the kind.
        var ordered = Column.FromSeries(new Series<int>([10, 40]).WithCategories(CategorySet.CreateOrdered(40, 10)));
        Assert.Equal(AxisKind.Category, KindOf(Panel.Create(Mark.Bars(ordered, Column.Copy([1, 2])))));

        static AxisKind KindOf(Panel panel) => Draw(panel).Panels[0].X!.Kind;
    }

    [Fact]
    public void TheDirectionIsThatOfTheDrawnAxis()
    {
        var points = Plots.Points([1, 10], [1, 10]);
        Check(points, false, false);
        Check(points.WithX(Axis.Linear().Reverse()), true, false);
        Check(points.WithY(Axis.Linear().Reverse()), false, true);

        // The first row of a heat map is at the top.
        var heatMap = Panel.Create(Mark.HeatMap(Column.Copy(["a", "b"]), Column.Copy(["c", "d"]), Column.Copy([1, 2])));
        Check(heatMap, false, true);
        Check(heatMap.WithY(Axis.Category().Reverse()), false, false);

        static void Check(Panel panel, bool x, bool y)
        {
            var placed = Draw(panel).Panels[0];
            Assert.Equal((x, y), (placed.X!.IsReversed, placed.Y!.IsReversed));

            // Positions grow to the right and down the page.
            Assert.Equal(x, placed.X.ToPosition(1) < placed.X.ToPosition(0));
            Assert.Equal(y, placed.Y.ToPosition(1) > placed.Y.ToPosition(0));
        }
    }

    /// <summary>Draws a point at each value, along both sides and in both directions, and checks which ones are drawn.</summary>
    private static void AssertDrawnInside<T>(Axis axis, T[] values, bool[] expected)
        where T : INumber<T>
    {
        var ones = Enumerable.Repeat(1, values.Length).ToArray();
        var rows = Enumerable.Range(0, values.Length).Where(row => expected[row]).ToArray();
        foreach (var direction in new[] { axis, axis.Reverse() })
        {
            var across = Draw(Plots.Points(values, ones).WithX(direction));
            Assert.Equal(expected, values.Select(across.Panels[0].X!.Contains));
            Assert.Equal(rows, DrawnRows(across));

            var up = Draw(Plots.Points(ones, values).WithY(direction));
            Assert.Equal(expected, values.Select(up.Panels[0].Y!.Contains));
            Assert.Equal(rows, DrawnRows(up));
        }
    }

    /// <summary>Checks the answer against the side that the painter finds, for values that no drawing with these limits can hold.</summary>
    private static void AssertPlaced<T>(PlotScale scale, T[] values, bool[] expected)
        where T : INumber<T>
    {
        var column = new PreparedColumn<T>("x", Column.Copy(values));
        Assert.Equal(expected, values.Select(scale.Contains));
        Assert.Equal(expected, values.Select((_, row) => scale.Place(column, row, out var _) == 0));
    }

    private static PlotScale[] BothDirections(Panel panel)
    {
        var axis = panel.X ?? Axis.Linear();
        return [Draw(panel.WithX(axis)).Panels[0].X!, Draw(panel.WithX(axis.Reverse())).Panels[0].X!];
    }

    private static int[] DrawnRows(PlotLayout layout, string panel = "panel-1") =>
        [.. NumberSink.Read(layout.Picture).Where(mark => mark.Layer == $"{panel}/layer-1").Select(mark => mark.Item)];

    private static PlotLayout Draw(Panel panel) => Draw(Figure.Single(panel));

    private static PlotLayout Draw(Figure figure) => Draw(figure.Prepare(Token));

    // Some values share a position on purpose, so the layout can warn about that.
    private static PlotLayout Draw(PreparedFigure figure)
    {
        var layout = FigureLayout.Create(figure, new(1200, 800), new FixedTextMeasurer(), out var faults, Token);
        Assert.NotNull(layout);
        Assert.DoesNotContain(faults, fault => fault.Code != PlotDiagnosticCode.PrecisionLoss);
        return layout;
    }
}
