// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class TableFrameTests
{
    [Fact]
    public void ExplicitStructuralZerosAreAllowedAndNonzeroRowsReportTheirSource()
    {
        var axis = TableAxis.Create<int>("key", [1, 2]);
        var keys = ReadOnlySeries.Create([2, 1], "key");
        var support = CellMask.Create([false, true]);
        var frame = ReadOnlyDataFrame.Create(keys, ReadOnlySeries.Create([3, 0], "n"));
        var table = CountTable.FromCells(frame, [axis], "n", support);
        Assert.Equal([1, 0], table.SourceRowMap.ToArray());
        var invalid = ReadOnlyDataFrame.Create(keys, ReadOnlySeries.Create([3, 1], "n"));
        var error = Assert.Throws<ArgumentException>("frame", () => CountTable.FromCells(invalid, [axis], "n", support));
        Assert.Contains("row 1", error.Message, StringComparison.Ordinal);
        Assert.Contains("cell 0", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ObservationsAddAndSourceRowsStayMappedThroughProjection()
    {
        var a = TableAxis.Create<string>("a", ["red", "blue", "green"]);
        var b = TableAxis.Create<int>("b", [9, 4]);
        var frame = ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([4, 9, 9, 9, 9], "b"),
            ReadOnlySeries.Create(["blue", "red", "blue", "red", "red"], name: "a",
                categories: ReadOnlyCategorySet.CreateOrdered<string>("blue", "red")));
        var table = CountTable.FromFrame(frame, [a, b]);
        Assert.Equal([3L, 0L, 1L, 1L, 0L, 0L], table.Counts.ToArray());
        Assert.Equal([3, 0, 2, 0, 0], table.SourceRowMap.ToArray());
        Assert.True(table.Support[5]);

        var moved = table.Reorder(b, a);
        Assert.Equal([4, 0, 1, 0, 0], moved.SourceRowMap.ToArray());
        var groups = moved.Project(a);
        Assert.Equal([1, 0, 1, 0, 0], groups.SourceRowMap.ToArray());
        Assert.Equal([3L, 2L, 0L], groups.Counts.ToArray());
        Assert.True(SamplingPlan.FixedBy(a).Apply(table).IsEmptyStratum(2));
    }

    [Fact]
    public void AShuffledSparseKeyedFrameRoundTripsTheDenseCounts()
    {
        var a = TableAxis.Create<int>("a", [10, 20]);
        var b = TableAxis.Create<string>("b", ["x", "y", "z"]);
        var mask = CellMask.Create([true, false, true, true, true, true]);
        var dense = CountTable.Create([a, b], [0, 0, 3, 5, 4_000_000_000, 0], mask);
        int[] order = [4, 2, 3, 0];
        var frame = ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create(order.Select(i => a.Levels<int>().Keys[dense.GetCoordinates(i)[0]]).ToArray(), "a"),
            ReadOnlySeries.Create(order.Select(i => b.Levels<string>().Keys[dense.GetCoordinates(i)[1]]).ToArray(), "b"),
            ReadOnlySeries.Create(order.Select(i => dense.Counts[i]).ToArray(), "n"));
        var keyed = CountTable.FromCells(frame, [a, b], countColumn: "n", support: mask);
        Assert.Equal(dense.Counts.ToArray(), keyed.Counts.ToArray());
        Assert.Equal(order, keyed.SourceRowMap.ToArray());
        Assert.True(dense.SourceRowMap.IsEmpty);
        Assert.Equal([1, 0, 1, 0], keyed.Project(a).SourceRowMap.ToArray());
        Assert.False(keyed.Support[1]);
        Assert.True(keyed.Support[5]);
    }

    [Fact]
    public void KeyedCountsRejectDuplicatesEvenWhenTheFirstCountIsZero()
    {
        var a = TableAxis.Create<int>("a", [1, 2]);
        var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([2, 2], "a"), ReadOnlySeries.Create([0, 3], "n"));
        Assert.Equal([0L, 2L], CountTable.FromFrame(frame, [a]).Counts.ToArray());
        var error = Assert.Throws<ArgumentException>(() => CountTable.FromCells(frame, [a], "n"));
        Assert.Contains("row 1", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => CountTable.FromCells(frame, [a], "a"));
        Assert.Throws<ArgumentException>(() => CountTable.FromFrame(frame, [a], CellMask.Create([true, false])));
    }

    [Fact]
    public void OnlyIndividualObservationsCanOutnumberTheCells()
    {
        var axis = TableAxis.Create<int>("a", [1]);
        var counts = new TestSeries("n");
        var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([1, 1], "a"), counts);
        Assert.Throws<ArgumentException>("frame", () => CountTable.FromCells(frame, [axis], "n", maxCells: 1));
        Assert.False(counts.WasRead);
        var observations = CountTable.FromFrame(frame, [axis], maxCells: 1);
        Assert.Equal(2, observations.Total);
        Assert.Equal([0, 0], observations.SourceRowMap.ToArray());
    }

    [Fact]
    public void AKeyMustBelongToTheSeriesCategoriesEvenWhenTheAxisContainsIt()
    {
        string[] keys = ["red", "red"];
        var column = ReadOnlySeries.Create(keys, "a", categories: ReadOnlyCategorySet.CreateOrdered<string>("red"));
        var frame = ReadOnlyDataFrame.Create(column);
        var axis = TableAxis.Create<string>("a", ["red", "blue"]);
        keys[1] = "blue"; // The series shares this array. Its declared categories have not changed.
        var error = Assert.Throws<ArgumentException>("frame", () => CountTable.FromFrame(frame, [axis]));
        Assert.Contains("row 1", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnImpossibleRowMapLengthIsRejectedBeforeReadingTheColumn()
    {
        var axis = TableAxis.Create<int>("a", [1, 2]);
        var keys = new TestSeries("a") { ReportedLength = Array.MaxLength + 1 };
        var frame = ReadOnlyDataFrame.Create(keys);
        Assert.Throws<ArgumentException>("frame", () => CountTable.FromFrame(frame, [axis]));
        Assert.False(keys.WasRead);
    }

    [Fact]
    public void KeysAndCountsMustStillHaveTheBoundRowCountWhenRead()
    {
        var axis = TableAxis.Create<int>("a", [1, 2]);
        var keys = ReadOnlyDataFrame.Create(new TestSeries("a") { ShrinkOnRead = true });
        Assert.Throws<ArgumentException>("frame", () => CountTable.FromFrame(keys, [axis]));
        var counts = ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([1, 2], "a"), new TestSeries("n") { ShrinkOnRead = true });
        Assert.Throws<ArgumentException>("frame", () => CountTable.FromCells(counts, [axis], "n"));
    }

    [Fact]
    public void CountMetadataMustAgreeWithTheColumn()
    {
        var axis = TableAxis.Create<int>("a", [1, 2]);
        var keys = ReadOnlySeries.Create([1, 2], "a");
        var wrongType = ReadOnlyDataFrame.Create(keys, new TestSeries("n") { ReportedType = typeof(double) });
        var wrongTag = ReadOnlyDataFrame.Create(keys, new TestSeries("n") { ReportedTag = SeriesDataType.Int64 });
        var categories = ReadOnlyCategorySet.CreateOrdered<int>(1, 2);
        var hiddenCategories = ReadOnlyDataFrame.Create(keys, new TestSeries("n", categories));
        var categorical = ReadOnlyDataFrame.Create(keys, ReadOnlySeries.Create([1, 2], "n", categories: categories));
        Assert.Throws<ArgumentException>("frame", () => CountTable.FromCells(wrongType, [axis], "n"));
        Assert.Throws<ArgumentException>("frame", () => CountTable.FromCells(wrongTag, [axis], "n"));
        Assert.Throws<ArgumentException>("frame", () => CountTable.FromCells(hiddenCategories, [axis], "n"));
        Assert.Throws<ArgumentException>("frame", () => CountTable.FromCells(categorical, [axis], "n"));
    }

    [Fact]
    public void UnknownMissingAndAmbiguousKeysFailBeforeTheyCanBecomeZeroCells()
    {
        var a = TableAxis.Create<string>("a", ["red", "blue"]);
        foreach (var value in new[] { "green", null })
        {
            var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create<string>(["blue", value!], "a"));
            var error = Assert.Throws<ArgumentException>(() => CountTable.FromFrame(frame, [a]));
            Assert.Contains("row 1", error.Message, StringComparison.Ordinal);
        }

        var repeated = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(["red"], "a"), ReadOnlySeries.Create([1], "a"));
        Assert.Throws<ArgumentException>(() => CountTable.FromFrame(repeated, [a]));
        var conflicting = ReadOnlyCategorySet.Create(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "red" });
        var categorical = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(["red"], name: "a", categories: conflicting));
        Assert.Throws<ArgumentException>(() => CountTable.FromFrame(categorical, [a]));
    }

    [Fact]
    public void OnlyNonnegativeIntegerColumnsCanSupplyCountsAndTheTotalIsChecked()
    {
        var a = TableAxis.Create<int>("a", [1, 2]);
        var keys = ReadOnlySeries.Create([1, 2], "a");
        var valid = ReadOnlyDataFrame.Create(keys, ReadOnlySeries.Create([0, 5], "n"));
        Assert.Equal(5, CountTable.FromCells(valid, [a], "n").Total);
        Assert.Throws<ArgumentOutOfRangeException>("maxCells", () => CountTable.FromFrame(valid, [a], maxCells: 1));
        Assert.Throws<ArgumentException>(() => CountTable.FromCells(valid, [a], "missing"));
        var invalid = ReadOnlyDataFrame.Create(keys, ReadOnlySeries.Create([1, -1], "n"));
        Assert.Throws<ArgumentException>(() => CountTable.FromCells(invalid, [a], "n"));
        var fractions = ReadOnlyDataFrame.Create(keys, ReadOnlySeries.Create([1.0, 2.5], "n"));
        Assert.Throws<ArgumentException>(() => CountTable.FromCells(fractions, [a], "n"));
        var overflow = ReadOnlyDataFrame.Create(keys, ReadOnlySeries.Create([long.MaxValue, 1L], "n"));
        Assert.Throws<OverflowException>(() => CountTable.FromCells(overflow, [a], "n"));
    }

    // A custom column can supply inconsistent metadata even in a built-in frame.
    private sealed class TestSeries(string name, ReadOnlyCategorySet<int>? categories = null)
        : ReadOnlySeries<int>([1, 2], name, categories), IReadOnlySeries<int>
    {
        public int ReportedLength { get; init; } = 2;
        public Type ReportedType { get; init; } = typeof(int);
        public SeriesDataType ReportedTag { get; init; } = SeriesDataType.Int32;
        public bool ShrinkOnRead { get; init; }
        public bool WasRead { get; private set; }

        int IReadOnlySeries.Length => WasRead && ShrinkOnRead ? 1 : ReportedLength;
        Type IReadOnlySeries.ItemType => ReportedType;
        SeriesDataType IReadOnlySeries.DataType => ReportedTag;
        bool IReadOnlySeries.IsCategorical => false;

        ReadOnlySpan<int> IReadOnlySeries<int>.AsReadOnlySpan()
        {
            WasRead = true;
            return ShrinkOnRead ? AsReadOnlySpan()[..1] : AsReadOnlySpan();
        }
    }
}
