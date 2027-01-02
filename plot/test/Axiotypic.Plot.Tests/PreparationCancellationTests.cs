// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Plot.Raster;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Plot.Tests;

/// <summary>Cancels preparation at a known check, or from a label that the caller's own code writes. No test depends on time.</summary>
public class PreparationCancellationTests
{
    private const int FewRows = 24;
    private const int ManyRows = 240;

    // The number counts the scans that read every row, without a sort. It follows from the statistic: points need a search for
    // gaps and the limits of two axes, which makes three. Ticks that the caller sets add one, even for two panels that share
    // them. Minor ticks add one too, and two more to compare them with the major ones. Shared categories add one for each panel,
    // to compare the labels. Contours read the corner of each cell, the two sides of each position twice and any missing values.
    // A heat map finds the row behind each cell, and then writes the number and both labels of the cell. A matrix has its cells
    // in order. A surface reads its values, and looks for a cell with four of them. The values that a statistic sorts are in _sorted.
    private static readonly Dictionary<string, (int Scans, Func<int, Figure> Create)> _marks = new()
    {
        ["points"] = (3, n => Single(Mark.Points(Rising(n), Mixed(n)))),
        ["points at instants"] = (3, n => Figure.Single(Panel.Create(Mark.Points(Instants(n), Mixed(n))).WithX(Axis.Utc()))),
        ["points with ticks"] = (4, n => Figure.Single(WithTicks(n))),
        ["points with minor ticks"] = (7, n => Figure.Single(
            WithTicks(n).WithX(Axis.Linear().WithTicks(Rising(n)).WithMinorTicks(Between(n))))),
        ["panels with shared ticks"] = (7, n => Figure.Grid(1, 2, WithTicks(n), WithTicks(n)).WithSharedX(AxisSharing.Grid)),
        ["panels with shared minor ticks"] = (10, n => Figure.Grid(
            1, 2, WithTicks(n), WithTicks(n).WithX(Axis.Linear().WithMinorTicks(Between(n)))).WithSharedX(AxisSharing.Grid)),
        ["points with color values"] = (6, n => Figure.Single(WithColors(n))),
        ["points with color values and a gap"] = (9, n => Single(
            Mark.Points(Column.Copy([double.NaN, .. Rising(n)]), Column.Copy(Mixed(n + 1))).WithColorValues(Rising(n + 1)))),
        ["panels with a shared color scale"] = (12, n => Figure.Grid(1, 2, WithColors(n), WithColors(n)).WithSharedColorScale()),
        ["steps with gaps"] = (5, n => Single(Mark.Step(Column.Copy(Rising(n)), WithGaps(n), StepPosition.Start))),
        ["area"] = (3, n => Single(Mark.Area(Rising(n), Mixed(n), 0))),
        ["ranges"] = (4, n => Single(Mark.RangeY(Rising(n), Rising(n), Rising(n), caps: true))),
        ["band"] = (4, n => Single(Mark.Band(Rising(n), Rising(n), Rising(n)))),
        ["rectangles"] = (5, n => Single(Mark.Rectangles(Rising(n), Rising(n), Mixed(n), Mixed(n)))),
        ["residuals"] = (3, n => Single(Mark.Residuals(Rising(n), Mixed(n)))),
        ["text"] = (3, n => Single(Mark.Text(Rising(n), Mixed(n), Keys(n)))),
        ["function"] = (4, n => Single(Mark.Function(Math.Sin, new(0, 10), n))),
        ["bars"] = (4, n => Single(Mark.Bars(Keys(n), Mixed(n)))),
        ["stacked bars"] = (6, n => Figure.Single(Panel.Create(Mark.Bars(Keys(n), Mixed(n))).WithBarLayout(BarLayout.Stacked))),
        ["panels with shared categories"] = (10, n => Figure.Grid(1, 2, WithBars(n), WithBars(n)).WithSharedX(AxisSharing.Grid)),
        ["counts"] = (8, n => Single(Mark.Counts(Keys(n)))),
        ["counts of declared categories"] = (9, n => Single(Mark.Counts(
            new ReadOnlySeries<string>(Keys(n), categories: ReadOnlyCategorySet.Create(Keys(n).ToHashSet()))))),
        ["histogram"] = (2, n => Single(Mark.Histogram(Mixed(n), Bins.Edges([-5.0, 0, 5]), HistogramScale.Count))),
        ["histogram with many bins"] = (3, n => Single(Mark.Histogram([0.5], Bins.Edges(Rising(n + 1)), HistogramScale.Density))),
        ["empirical distribution"] = (5, n => Single(Mark.Ecdf(Mixed(n)))),
        ["empirical distribution of ties"] = (5, n => Single(Mark.Ecdf(new double[n]))),
        ["quantiles"] = (6, n => Single(Mark.QqPlot(Mixed(n), new NormalDistribution(0, 1)))),
        ["box plot"] = (4, n => Single(Mark.BoxPlot(Mixed(n)))),
        ["box plot with outliers"] = (4, n => Single(Mark.BoxPlot(WithOutliers(n)))),
        ["violin"] = (5, n => Single(Mark.Violin(Mixed(n)))),
        ["violin with limits"] = (6, n => Single(Mark.Violin(Mixed(n), new() { Density = new() { Lower = -10, Upper = 10 } }))),
        ["violin of ties"] = (5, n => Single(Mark.Violin(new double[n]))),
        ["contours"] = (5, n => Single(Mark.Contours((x, y) => x + y, new(0, 1), new(0, 1), 2, n / 2, [0.9]))),
        ["contours with a gap"] = (6, n => Single(Mark.Contours(
            (x, y) => x + y == 0 ? double.NaN : x + y, new(0, 1), new(0, 1), 2, n / 2, [0.9]))),
        ["heat map"] = (11, n => Single(Mark.HeatMap(Keys(n), OneRow(n), Mixed(n)))),
        ["heat map of a matrix"] = (7, n => Single(Mark.HeatMap<string, string, double>(Keys(n), ["row"], Tensor.Create(Mixed(n), [1, n])))),
        ["heat map without some labels"] = (13, n => Single(Mark.HeatMap(
            Column.Copy(Keys(2 * n), [.. Enumerable.Range(0, 2 * n).Select(i => i < n)]), Column.Copy(OneRow(2 * n)), Column.Copy(Mixed(2 * n))))),
        ["surface"] = (1, n => Figure.Single(Plots.Surface((x, y) => x + y, new(0, 1), new(0, 1), 2, n / 2))),
        ["surface without a cell"] = (2, n => Figure.Single(Plots.Surface((x, y) => x == 0 ? double.NaN : y, new(0, 1), new(0, 1), 2, n / 2))),
    };

    // A rank has an order for equal values, and a group of a box plot or violin plot needs none.
    private static readonly Dictionary<string, (Func<int, double[]> Values, bool ByRow)> _sorted = new()
    {
        ["empirical distribution"] = (Mixed, true),
        ["empirical distribution of ties"] = (n => new double[n], true),
        ["quantiles"] = (Mixed, true),
        ["box plot"] = (Mixed, false),
        ["box plot with outliers"] = (WithOutliers, false),
        ["violin"] = (Mixed, false),
        ["violin with limits"] = (Mixed, false),
        ["violin of ties"] = (n => new double[n], false),
    };

    public static TheoryData<string> Marks => [.. _marks.Keys];

    [Theory]
    [MemberData(nameof(Marks))]
    public void CancellationAtAnyCheckThrowsWithTheTokenAndReturnsNothing(string mark)
    {
        var figure = _marks[mark].Create(FewRows);
        var expected = Describe(PrepareWithoutToken(figure));
        var checks = CountChecks(figure);

        for (var last = 1; last <= checks; last++)
        {
            using var source = new CancellationTokenSource();
            var made = 0;
            var (prepared, diagnostics) = (_sentinel, _noDiagnostics);
            var error = Assert.Throws<OperationCanceledException>(() => figure.TryPrepare(
                new PreparationCancellation(source.Token, () =>
                {
                    if (++made == last)
                    {
                        source.Cancel();
                    }
                }),
                out prepared, out diagnostics));

            Assert.Equal(source.Token, error.CancellationToken);
            Assert.Equal(last, made);
            Assert.Same(_sentinel, prepared);
            Assert.Equal(_noDiagnostics, diagnostics);
        }

        Assert.Equal(expected, Describe(PrepareWithoutToken(figure)));
    }

    [Theory]
    [MemberData(nameof(Marks))]
    public void EveryScanChecksTheTokenForEachRow(string mark)
    {
        var (scans, create) = _marks[mark];
        var comparisons = _sorted.TryGetValue(mark, out var sorted) ? CountComparisons(sorted.Values(ManyRows), sorted.ByRow) : 0;
        var rows = CountChecks(create(ManyRows)) - comparisons;

        // Single checks, such as one per layer, and the points of a contour line add less than another scan.
        Assert.InRange(rows, scans * ManyRows, ((scans + 1) * ManyRows) - 1);
    }

    [Theory]
    [MemberData(nameof(Marks))]
    public void ALiveTokenChangesNothingAndCanBeCanceledLater(string mark)
    {
        var figure = _marks[mark].Create(FewRows);
        using var source = new CancellationTokenSource();
        var prepared = figure.Prepare(source.Token);
        Assert.True(figure.TryPrepare(source.Token, out var tried, out var diagnostics));
        Assert.Empty(diagnostics);

        // The table finds its source rows only now.
        source.Cancel();
        var expected = Describe(PrepareWithoutToken(figure));
        Assert.Equal(expected, Describe(prepared));
        Assert.Equal(expected, Describe(tried));
    }

    [Fact]
    public void ACanceledTokenStopsBeforeTheFirstRow()
    {
        var figure = Figure.Single(Plots.Line([0, 1], [1.0, double.PositiveInfinity]));
        var token = new CancellationToken(true);
        var (prepared, diagnostics) = (_sentinel, _noDiagnostics);
        Assert.Equal(token, Assert.Throws<OperationCanceledException>(() => figure.Prepare(token)).CancellationToken);
        Assert.Equal(token, Assert.Throws<OperationCanceledException>(
            () => figure.Layout(new(640, 480), Figure.DefaultTextStyle(), CultureInfo.InvariantCulture, token)).CancellationToken);
        Assert.Equal(token, Assert.Throws<OperationCanceledException>(
            () => figure.TryPrepare(token, out prepared, out diagnostics)).CancellationToken);
        Assert.Same(_sentinel, prepared);
        Assert.Equal(_noDiagnostics, diagnostics);
    }

    [Fact]
    public void CancellationDuringPreparationReachesEveryPublicCallAndWritesNothing()
    {
        // Row 0 of the first layer already has a fault, so without the cancellation each call would throw a PlotException.
        AssertCanceled((figure, token) => figure.Prepare(token));
        AssertCanceled((figure, token) => figure.TryPrepare(token, out _, out _));
        AssertCanceled((figure, token) => figure.Layout(token));
        AssertCanceled((figure, token) => figure.Layout(new(640, 480), Figure.DefaultTextStyle(), CultureInfo.InvariantCulture, token));
        AssertCanceled((figure, token) => figure.ToBitmap(cancellationToken: token));
        using var stream = new MemoryStream();
        AssertCanceled((figure, token) => figure.WritePng(stream, cancellationToken: token));
        Assert.Equal(0, stream.Length);

        static void AssertCanceled(Action<Figure, CancellationToken> run)
        {
            using var source = new CancellationTokenSource();
            var figure = Figure.Single(Panel.Create(
                Mark.Points([new Place("a", null)], [double.PositiveInfinity]),
                Mark.Points([new Place("a", source)], [1.0])).WithX(Axis.Category()));
            var error = Assert.Throws<OperationCanceledException>(() => run(figure, source.Token));
            Assert.Equal(source.Token, error.CancellationToken);
        }
    }

    [Fact]
    public void WithoutCancellationATokenGivesEveryProblem()
    {
        var figure = Figure.Single(Plots.Line([0, double.NegativeInfinity], [double.PositiveInfinity, 1.0]));
        using var source = new CancellationTokenSource();
        Assert.False(figure.TryPrepare(out _, out var expected));
        Assert.Equal(2, expected.Length);
        Assert.False(figure.TryPrepare(source.Token, out var prepared, out var diagnostics));
        Assert.Null(prepared);
        Assert.Equal(Texts(expected), Texts(diagnostics));
        Assert.Equal(Texts(expected), Texts(Assert.Throws<PlotException>(() => figure.Prepare(source.Token)).Diagnostics));
        Assert.Equal(Texts(expected), Texts(Assert.Throws<PlotException>(() => figure.Layout(source.Token)).Diagnostics));

        static IEnumerable<string?> Texts(ImmutableArray<PlotDiagnostic> diagnostics) => diagnostics.Select(item => item.ToString());
    }

    [Fact]
    public void InvalidInstantsCheckTheTokenForEachRow()
    {
        // No row is valid, so each one that the scan reaches adds a problem.
        var times = Enumerable.Repeat(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Unspecified), ManyRows).ToArray();
        var figure = Figure.Single(Panel.Create(Mark.Points(times, Mixed(ManyRows))).WithX(Axis.Utc()));
        var checks = 0;
        Assert.False(figure.TryPrepare(new PreparationCancellation(default, () => checks++), out _, out var diagnostics));
        Assert.Equal(ManyRows, diagnostics.Length);
        Assert.InRange(checks, 3 * ManyRows, (4 * ManyRows) - 1);
    }

    [Fact]
    public void SharedAxesOfAGridCheckTheToken()
    {
        var panel = Plots.Points([1, 2], [3, 4]);
        var separate = Figure.Grid(1, 2, panel, panel);
        var shared = separate.WithSharedX(AxisSharing.Grid).WithSharedY(AxisSharing.Grid);
        Assert.Equal(CountChecks(separate) + 4, CountChecks(shared));
    }

    private static readonly PreparedFigure _sentinel = Figure.Single(Plots.Points([1], [1])).Prepare();

    private static readonly ImmutableArray<PlotDiagnostic> _noDiagnostics =
        [new(PlotDiagnosticCode.InvalidData, "This was here before the call.")];

    private static PreparedFigure PrepareWithoutToken(Figure figure)
    {
#pragma warning disable xUnit1051 // The overload without a token is what the others are compared with.
        return figure.Prepare();
#pragma warning restore xUnit1051
    }

    private static Figure Single(Layer layer) => Figure.Single(Panel.Create(layer));

    private static int CountChecks(Figure figure)
    {
        using var source = new CancellationTokenSource();
        var checks = 0;
        Assert.True(figure.TryPrepare(new PreparationCancellation(source.Token, () => checks++), out _, out _));
        return checks;
    }

    private static int CountComparisons(double[] values, bool byRow)
    {
        var count = 0;
        int[] rows = [.. Enumerable.Range(0, values.Length)];
        Array.Sort(rows, (a, b) =>
        {
            count++;
            var order = values[a].CompareTo(values[b]);
            return order != 0 || !byRow ? order : a.CompareTo(b);
        });
        return count;
    }

    // The picture and every number behind it.
    private static string Describe(PreparedFigure figure)
    {
        using var stream = new MemoryStream();
        figure.Layout(new(1600, 800), Figure.DefaultTextStyle(), CultureInfo.InvariantCulture).WriteSvg(stream);
        var lines = new List<string> { figure.Summary, Convert.ToBase64String(stream.ToArray()) };
        var tables = figure.Surface is { } surface
            ? [surface.Table]
            : figure.Panels[0].Layers.Select(layer => layer.Table).OfType<PreparedTable>();
        foreach (var table in tables)
        {
            lines.AddRange(table.Columns.Where(column => column.IsNumeric)
                .Select(column => $"{column.Name}: {string.Join(' ', table.ExactValues(column.Name))}"));
            lines.Add(string.Join('|', table.SourceRows.Select(rows => string.Join(' ', rows))));
            lines.Add(string.Join('|', table.OutlierRows.Select(rows => string.Join(' ', rows))));
            lines.Add(string.Join(' ', table.OmittedRows));
        }

        return string.Join('\n', lines);
    }

    private static Panel WithBars(int count) => Panel.Create(Mark.Bars(Keys(count), Mixed(count)));

    private static Panel WithColors(int count) => Panel.Create(Mark.Points(Rising(count), Mixed(count)).WithColorValues(Mixed(count)));

    private static Panel WithTicks(int count) =>
        Panel.Create(Mark.Points(Rising(count), Mixed(count))).WithX(Axis.Linear().WithTicks(Rising(count)));

    private static DateTimeOffset[] Instants(int count) =>
        [.. Enumerable.Range(0, count).Select(i => new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).AddDays(i))];

    private static double[] Between(int count) => [.. Enumerable.Range(0, count).Select(i => i + 0.5)];

    private static double[] Rising(int count) => [.. Enumerable.Range(0, count).Select(i => (double)i)];

    // The values are distinct and in no order, and lie between -3 and 3.
    private static double[] Mixed(int count) => [.. Enumerable.Range(0, count).Select(i => 3 * Math.Sin(1 + (2.0 * i)))];

    private static double[] WithOutliers(int count) => [.. Enumerable.Range(0, count).Select(i => i % 6 == 0 ? 7.0 * i : 1)];

    private static Column<double> WithGaps(int count) => Column.Copy(Mixed(count), [.. Enumerable.Range(0, count).Select(i => i % 3 != 2)]);

    private static string[] OneRow(int count) => [.. Enumerable.Repeat("row", count)];

    private static string[] Keys(int count) => [.. Enumerable.Range(0, count).Select(i => i.ToString(CultureInfo.InvariantCulture))];

    /// <summary>A category that can cancel when preparation writes its label.</summary>
    private sealed class Place(string name, CancellationTokenSource? source) : IEquatable<Place>
    {
        private readonly string _name = name;

        public bool Equals(Place? other) => other?._name == _name;

        public override bool Equals(object? obj) => Equals(obj as Place);

        public override int GetHashCode() => _name.GetHashCode(StringComparison.Ordinal);

        public override string ToString()
        {
            source?.Cancel();
            return _name;
        }
    }
}
