// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Plot.Tests;

/// <remarks>The expected densities are fractions from Python's <c>fractions</c> module, rounded once to a double.</remarks>
public class HistogramTests
{
    private static readonly double[] _values = [0, 1, 1, 2, 4];
    private static readonly Bins _bins = Bins.Edges([0.0, 1, 4]);

    [Fact]
    public void EdgesZeroOneAndFourGiveTheCountsAndDensitiesOfTheExample()
    {
        var layer = Mark.Histogram(_values, _bins, HistogramScale.Density).WithKey("heights");

        var table = Figure.Single(Panel.Create(layer)).Prepare().Table("heights");

        Assert.Equal([0.0, 1], table.Values<double>("lower"));
        Assert.Equal([1.0, 4], table.Values<double>("upper"));
        Assert.Equal([1, 4], table.Values<int>("count"));
        Assert.Equal([1 / 5.0, 4 / 15.0], table.Values<double>("density"));
        Assert.Equal((0, 0), (table.CountBelow, table.CountAbove));

        // The widths are 1 and 3. Each density is off by at most half of its last bit.
        Assert.Equal(1, table.Values<double>("density")[0] + (3 * table.Values<double>("density")[1]), 1e-15);
    }

    [Fact]
    public void ABinHasItsLeftEdgeAndOnlyTheLastHasItsRightEdge()
    {
        double[] edges = [0, 0.1, 0.3, 1];
        var values = edges.SelectMany(edge => new[] { Math.BitDecrement(edge), edge, Math.BitIncrement(edge) }).ToArray();

        // Of the three values at the first edge, one is out. At each inner edge, one goes left and two go right. At the last edge, only
        // the value above is out.
        AssertHistogram(values, Bins.Edges(edges), [3, 3, 4], 1, 1);
        AssertHistogram([.. values, -0.0], Bins.Edges(edges), [4, 3, 4], 1, 1);
        AssertHistogram([-0.0], Bins.Edges([-0.0, 1.0]), [1], 0, 0);
        AssertHistogram([0.0], Bins.Edges([-0.0, 1.0]), [1], 0, 0);
    }

    [Fact]
    public void LargeIntegersAndDecimalsStayExact()
    {
        const long limit = 1L << 53;

        // As doubles, the first two edges are equal, and so are the values beside them.
        AssertHistogram([limit - 1, limit, limit + 1, limit + 2, limit + 3], Bins.Edges([limit, limit + 1, limit + 3]), [1, 3], 1, 0);
        AssertHistogram(
            [Int128.MaxValue, Int128.MaxValue - 1, Int128.MinValue],
            Bins.Edges([Int128.MinValue, Int128.MaxValue - 1, Int128.MaxValue]),
            [1, 2],
            0,
            0);
        AssertHistogram(
            [1.0000000000000000000000000001m, 1m, 0.9999999999999999999999999999m],
            Bins.Edges([1m, 1.0000000000000000000000000001m, 2m]),
            [1, 1],
            1,
            0);
        AssertHistogram([BigInteger.Pow(10, 40)], Bins.Edges([BigInteger.Pow(10, 40), BigInteger.Pow(10, 40) + 1]), [1], 0, 0);
    }

    [Fact]
    public void ValuesAndEdgesOfDifferentTypesAreComparedExactly()
    {
        const long limit = 1L << 53;

        // The double nearest to 0.1 is above it, and the one nearest to 0.3 is below it.
        AssertHistogram([0.1m, 0.3m, 0.2m], Bins.Edges([0, 0.1, 0.3, 1]), [1, 1, 1], 0, 0);

        // Rounding the values to doubles would move the middle one to an edge.
        AssertHistogram([limit, limit + 1, limit + 2], Bins.Edges([(double)limit, limit + 2]), [3], 0, 0);
        AssertHistogram([limit, limit + 1, limit + 2], Bins.Edges([(double)limit - 1, limit, limit + 2]), [0, 3], 0, 0);
        AssertHistogram([(NaInt<int>)3], Bins.Edges([(Half)1, (Half)3]), [1], 0, 0);
    }

    [Fact]
    public void ManyValuesMatchTheReference()
    {
        // A generator that is easy to repeat in another language.
        var state = 12345L;
        var values = new double[1000];
        for (var i = 0; i < values.Length; i++)
        {
            state = ((state * 1103515245) + 12345) % (1L << 31);
            values[i] = (state >> 8) % 997 / 64.0;
        }

        var table = Table(values, Bins.Edges([0.1, 0.7, 2.5, 2.625, 9.3, 15.5]));

        Assert.Equal([36, 104, 7, 438, 401], table.Values<int>("count"));
        Assert.Equal(
            [0.06085192697768763, 0.058598151904439934, 0.056795131845841784, 0.06654967294938122, 0.06559575999476543],
            table.Values<double>("density"));
        Assert.Equal((8, 6), (table.CountBelow, table.CountAbove));
    }

    [Fact]
    public void ManyBinsMatchASimpleSearch()
    {
        // The search for an edge starts at the one before, with steps that grow. Mix empty bins with full ones.
        var random = new Philox(125);
        for (var round = 0; round < 200; round++)
        {
            var values = Enumerable.Range(0, (int)(random.NextDouble() * 60)).Select(_ => (int)(random.NextDouble() * 40)).ToArray();
            var edges = Enumerable.Range(0, 60).Where(_ => (int)(random.NextDouble() * 3) == 0).Append(60).Append(61).ToArray();

            var counts = edges.Zip(edges.Skip(1), (low, high) => values.Count(value => value >= low && value < high)).ToArray();

            AssertHistogram(values, Bins.Edges(edges), counts, values.Count(value => value < edges[0]), 0);
        }
    }

    [Fact]
    public void EachBinKnowsItsRowsInOrder()
    {
        var layer = Prepare(Mark.Histogram([1.0, 9, 0, 1, -5, 2, 4, 0], _bins, HistogramScale.Count));

        var source = Assert.IsType<RowSetSource>(layer.Source);
        Assert.Equal([0, 2, 6], source.Offsets);
        Assert.Equal([2, 7, 0, 3, 5, 6], source.Rows);

        // A sort keeps equal values in order in a short list, but not in a long one.
        var values = Enumerable.Range(0, 1000).Select(row => row * 7 % 5).ToArray();
        var many = Assert.IsType<RowSetSource>(Prepare(Mark.Histogram(values, Bins.Edges([1, 3, 5]), HistogramScale.Count)).Source);
        Assert.Equal(Enumerable.Range(0, 1000).Where(row => values[row] is 1 or 2), many.Rows[..many.Offsets[1]]);
        Assert.Equal(Enumerable.Range(0, 1000).Where(row => values[row] is 3 or 4), many.Rows[many.Offsets[1]..]);
    }

    [Fact]
    public void ValuesOutsideTheEdgesAreNotPartOfTheTotal()
    {
        // The five values inside give the densities of the example, whatever is outside.
        var table = Table([-3, .. _values, 5, 6], _bins);

        Assert.Equal([1, 4], table.Values<int>("count"));
        Assert.Equal([1 / 5.0, 4 / 15.0], table.Values<double>("density"));
        Assert.Equal((1, 2), (table.CountBelow, table.CountAbove));
    }

    [Fact]
    public void NoValueInAnyBinGivesZeroCountsAndNoDensity()
    {
        foreach (var values in new[] { Array.Empty<double>(), [7.0, 8, -1] })
        {
            var table = Table(values, _bins);
            Assert.Equal([0, 0], table.Values<int>("count"));
            Assert.Equal([double.NaN, double.NaN], table.Values<double>("density"));
            Assert.Equal(values.Length, table.CountBelow + table.CountAbove);

            // The caller chose the edges, so they are the limits. A zero count is known, and a density is not.
            var counts = PreparePanel(Mark.Histogram(values, _bins, HistogramScale.Count));
            Assert.Equal(("0", "4"), Limits(counts.X));
            Assert.Equal(("0", "1"), Limits(counts.Y));
            var densities = PreparePanel(Mark.Histogram(values, _bins, HistogramScale.Density));
            Assert.Equal(("0", "4"), Limits(densities.X));
            Assert.Null(densities.Y.Domain);
            Assert.Empty(densities.Layers[0].Runs);
        }
    }

    [Fact]
    public void TheHeightsFollowTheScale()
    {
        Assert.Equal(("0", "4"), Limits(PreparePanel(Mark.Histogram(_values, _bins, HistogramScale.Count)).Y));

        // This is the double nearest to 4/15.
        Assert.Equal(
            ExactNumber.FromDouble(4 / 15.0),
            PreparePanel(Mark.Histogram(_values, _bins, HistogramScale.Density)).Y.Domain!.End);
    }

    [Fact]
    public void LimitsOnTheAxisDoNotChangeTheCounts()
    {
        var panel = Panel.Create(Mark.Histogram(_values, _bins, HistogramScale.Count)).WithX(Axis.Linear(new Range<int>(2, 3)));

        Assert.Equal([1, 4], Figure.Single(panel).Prepare().Table("layer-1").Values<int>("count"));
    }

    [Fact]
    public void MissingValuesAreReportedOnceWithTheirNumber()
    {
        AssertMissing([0, double.NaN, 1, double.NaN], "Layer 'h' has 2 missing values in its x channel. The first is in row 1. Use MissingValues.Omit");
        AssertMissing([0, double.NaN], "Layer 'h' has 1 missing value in its x channel. The first is in row 1.");

        // This type stores its NA as an integer, which looks finite.
        AssertMissing([(NaInt<int>)1, NaInt<int>.Na], "Layer 'h' has 1 missing value");

        static void AssertMissing<T>(T[] values, string message)
            where T : notnull
        {
            var layer = Mark.Histogram(values, _bins, HistogramScale.Density).WithKey("h");
            Assert.False(Figure.Single(Panel.Create(layer)).TryPrepare(out _, out var faults));
            var fault = Assert.Single(faults);
            Assert.Equal((PlotDiagnosticCode.MissingValue, "h", "x", 1), (fault.Code, fault.Layer, fault.Channel, fault.Row));
            Assert.StartsWith(message, fault.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void OmittedValuesAreInNoCountAndNoDensity()
    {
        // The values that are left are those of the example, with one on each side of the edges.
        double[] values = [double.NaN, 0, -1, 1, double.NaN, 1, 2, 9, 4, double.NaN];

        var layer = Prepare(Mark.Histogram(values, _bins, HistogramScale.Density, MissingValues.Omit));

        Assert.Equal([1, 4], layer.Table!.Values<int>("count"));
        Assert.Equal([1 / 5.0, 4 / 15.0], layer.Table.Values<double>("density"));
        Assert.Equal((1, 1), (layer.Table.CountBelow, layer.Table.CountAbove));
        Assert.Equal([0, 4, 9], layer.Excluded);

        // The rows are still those of the caller.
        Assert.Equal([1, 3, 5, 6, 8], Assert.IsType<RowSetSource>(layer.Source).Rows);
        Assert.Equal([1], Prepare(Mark.Histogram([(NaInt<int>)1, NaInt<int>.Na], _bins, HistogramScale.Count, MissingValues.Omit)).Excluded);
        Assert.Empty(Prepare(Mark.Histogram(_values, _bins, HistogramScale.Count)).Excluded);
    }

    [Theory]
    [InlineData(MissingValues.Reject)]
    [InlineData(MissingValues.Omit)]
    public void EveryInfiniteValueIsReportedWithItsRow(MissingValues missing)
    {
        var layer = Mark.Histogram([0, double.NegativeInfinity, 1, double.PositiveInfinity], _bins, HistogramScale.Density, missing).WithKey("h");

        Assert.False(Figure.Single(Panel.Create(layer)).TryPrepare(out _, out var faults));

        Assert.All(faults, fault => Assert.Equal((PlotDiagnosticCode.InvalidData, "h", "x"), (fault.Code, fault.Layer, fault.Channel)));
        Assert.Equal([1, 3], faults.Select(fault => fault.Row));
        Assert.StartsWith("Layer 'h' has an infinite value in row 1 of its x channel.", faults[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TextCategoriesAndACategoryAxisAreReported()
    {
        AssertMismatch(Panel.Create(Mark.Histogram(["a"], _bins, HistogramScale.Count)));
        AssertMismatch(Panel.Create(Mark.Histogram([1], _bins, HistogramScale.Count)).WithX(Axis.Category()));
        var codes = Column.FromSeries(new Series<int>([1]).WithCategories(CategorySet.Create([1])));
        AssertMismatch(Panel.Create(Mark.Histogram(codes, _bins, HistogramScale.Count)));

        static void AssertMismatch(Panel panel)
        {
            Assert.False(Figure.Single(panel).TryPrepare(out _, out var faults));
            var fault = Assert.Single(faults);
            Assert.Equal((PlotDiagnosticCode.AxisTypeMismatch, "x"), (fault.Code, fault.Channel));
        }
    }

    [Fact]
    public void ADensityThatIsTooLargeIsReportedOnlyWhenItIsDrawn()
    {
        var bins = Bins.Edges([0, double.Epsilon]);

        Assert.False(Figure.Single(Panel.Create(Mark.Histogram([0.0], bins, HistogramScale.Density))).TryPrepare(out _, out var faults));
        Assert.Equal((PlotDiagnosticCode.InvalidData, "y"), (Assert.Single(faults).Code, faults[0].Channel));
        Assert.Equal([double.PositiveInfinity], Table([0.0], bins).Values<double>("density"));

        // The width is 2¹⁰²⁴, which is more than the largest double.
        var half = Math.ScaleB(1, 1023);
        Assert.Equal([Math.ScaleB(1, -1024)], Table([0.0], Bins.Edges([-half, half])).Values<double>("density"));
    }

    [Fact]
    public void EdgesMustBeFiniteAndIncrease()
    {
        Assert.Throws<ArgumentNullException>("edges", () => Bins.Edges<double>(null!));
        Assert.Throws<ArgumentException>("edges", () => Bins.Edges<double>([]));
        Assert.Throws<ArgumentException>("edges", () => Bins.Edges([1]));
        Assert.Throws<ArgumentException>("edges", () => Bins.Edges([0, 1, 1]));
        Assert.Throws<ArgumentException>("edges", () => Bins.Edges([0.0, -0.0]));
        Assert.Throws<ArgumentException>("edges", () => Bins.Edges([1, 0]));
        Assert.Throws<ArgumentException>("edges", () => Bins.Edges([0, double.NaN]));
        Assert.Throws<ArgumentException>("edges", () => Bins.Edges([0, double.PositiveInfinity]));
        Assert.Throws<ArgumentException>("edges", () => Bins.Edges([(NaInt<int>)0, NaInt<int>.Na]));
        Assert.Throws<ArgumentException>("edges", () => Bins.Edges(['a', 'b']));

        // As doubles, these would be equal.
        Assert.Equal(1, Bins.Edges([(1L << 53), (1L << 53) + 1]).Count);
    }

    [Fact]
    public void TheEdgesAndTheValuesAreCopies()
    {
        double[] values = [.. _values];
        double[] edges = [0, 1, 4];
        var figure = Figure.Single(Panel.Create(Mark.Histogram(values, Bins.Edges(edges), HistogramScale.Count)));

        (values[0], edges[1]) = (4, 3);

        Assert.Equal([1, 4], figure.Prepare().Table("layer-1").Values<int>("count"));
    }

    [Fact]
    public void EqualHistogramsAreEqual()
    {
        var layer = Mark.Histogram(_values, _bins, HistogramScale.Count);
        var same = Mark.Histogram(Column.Copy(_values), Bins.Edges([0.0, 1, 4]), HistogramScale.Count, MissingValues.Reject);
        Layer[] others =
        [
            Mark.Histogram(_values, _bins, HistogramScale.Density),
            Mark.Histogram(_values, _bins, HistogramScale.Count, MissingValues.Omit),
            Mark.Histogram(_values, Bins.Edges([0.0, 2, 4]), HistogramScale.Count),
            Mark.Histogram(_values, Bins.Edges([0, 1, 4]), HistogramScale.Count),
            Mark.Histogram(_values[1..], _bins, HistogramScale.Count),
        ];

        Assert.Equal(layer, same);
        Assert.Equal(layer.GetHashCode(), same.GetHashCode());
        Assert.All(others, other => Assert.NotEqual(layer, other));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => Mark.Histogram(_values, _bins, (HistogramScale)2));
        Assert.Throws<ArgumentOutOfRangeException>("missing", () => Mark.Histogram(_values, _bins, HistogramScale.Count, (MissingValues)2));
        Assert.Throws<ArgumentNullException>("bins", () => Mark.Histogram(_values, null!, HistogramScale.Count));
        Assert.Throws<ArgumentNullException>("values", () => Mark.Histogram((double[])null!, _bins, HistogramScale.Count));
    }

    [Fact]
    public void ATableNamesWhatItHas()
    {
        var table = Table(_values, _bins);

        var missing = Assert.Throws<ArgumentException>("column", () => table.Values<int>("height"));
        Assert.StartsWith("The table has no column 'height'. Its columns are lower, upper, count, density.", missing.Message, StringComparison.Ordinal);
        var type = Assert.Throws<ArgumentException>("column", () => table.Values<double>("count"));
        Assert.StartsWith("The column 'count' has the type Int32, not Double.", type.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>("column", () => table.Values<int>(null!));
    }

    private static void AssertHistogram<T>(T[] values, Bins bins, int[] counts, int below, int above)
        where T : notnull
    {
        var table = Table(values, bins);
        Assert.Equal(counts, table.Values<int>("count"));
        Assert.Equal((below, above), (table.CountBelow, table.CountAbove));
    }

    private static PreparedTable Table<T>(T[] values, Bins bins)
        where T : notnull
    {
        return Prepare(Mark.Histogram(values, bins, HistogramScale.Count)).Table!;
    }

    private static PreparedLayer Prepare(Layer layer)
    {
        return PreparePanel(layer).Layers[0];
    }

    private static PreparedPanel PreparePanel(Layer layer)
    {
        return Figure.Single(Panel.Create(layer)).Prepare().Panels[0];
    }

    private static (string, string) Limits(PreparedScale scale)
    {
        return ($"{scale.Domain?.Start}", $"{scale.Domain?.End}");
    }
}
