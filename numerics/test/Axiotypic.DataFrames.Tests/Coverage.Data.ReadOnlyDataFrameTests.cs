// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public class CoverageDataReadOnlyDataFrameTests
{
    [Fact]
    public void Empty_HasNoColumnsRowsOrCells()
    {
        var frame = ReadOnlyDataFrame.Empty;

        Assert.Null(frame.Name);
        Assert.Empty(frame);
        Assert.Empty(frame.Rows);
        Assert.Equal(0, frame.FlattenedLength);
        Assert.Null(frame["anything"]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => frame[0]);
    }

    [Fact]
    public void Constructor_WithNullColumns_ThrowsArgumentNullException()
    {
        _ = Assert.Throws<ArgumentNullException>(() => new ReadOnlyDataFrame(null!));
        _ = Assert.Throws<ArgumentNullException>("columns", () => new ReadOnlyDataFrame(null!, "name"));
        _ = Assert.Throws<ArgumentNullException>("columns", () => new ReadOnlyDataFrame([null!]));
    }

    [Fact]
    public void Constructor_WithColumnsOfDifferentLengths_ThrowsNumericsArgumentException()
    {
        var ex = Assert.Throws<NumericsArgumentException>(
            () => new ReadOnlyDataFrame([ReadOnlySeries.Create([1, 2]), ReadOnlySeries.Create([1.5])]));

        Assert.Equal("Each collection must have the same length.", ex.Message);
        _ = Assert.Throws<NumericsArgumentException>(
            () => ReadOnlyDataFrame.Create([ReadOnlySeries.Create([1, 2]), ReadOnlySeries.Create<int>([])]));
    }

    [Fact]
    public void Constructor_KeepsTheNameAndTheColumnOrder()
    {
        var a = ReadOnlySeries.Create([1, 2, 3], "a");
        var b = ReadOnlySeries.Create([1.5, 2.5, 3.5], "b");

        var frame = new ReadOnlyDataFrame([a, b], "frame");

        Assert.Equal("frame", frame.Name);
        Assert.Equal(2, frame.Count);
        Assert.Same(a, frame[0]);
        Assert.Same(b, frame[1]);
        Assert.Same(b, frame["b"]);
        Assert.Null(frame["B"]);
        Assert.Equal(6, frame.FlattenedLength);
        Assert.Equal(3, frame.Rows.Count);
    }

    [Fact]
    public void FlattenedLength_RejectsOverflowWhenColumnsShareStorage()
    {
        var column = new ReadOnlySeries<byte>(new byte[65536]);
        var frame = new ReadOnlyDataFrame([.. Enumerable.Repeat(column, 32768)]);
        _ = Assert.Throws<OverflowException>(() => frame.FlattenedLength);
    }

    [Fact]
    public void FlattenedLength_OfAFrameOfEmptyColumns_IsZero()
    {
        var frame = new ReadOnlyDataFrame([ReadOnlySeries.Create<int>([], "a"), ReadOnlySeries.Create<int>([], "b")]);

        Assert.Equal(2, frame.Count);
        Assert.Equal(0, frame.FlattenedLength);
        Assert.Empty(frame.Rows);
    }

    [Fact]
    public void Create_WithASpan_CopiesTheColumnList()
    {
        ReadOnlySeries[] columns = [ReadOnlySeries.Create([1, 2], "a"), ReadOnlySeries.Create([3, 4], "b")];

        var frame = ReadOnlyDataFrame.Create((ReadOnlySpan<ReadOnlySeries>)columns);
        columns[0] = ReadOnlySeries.Create([9, 9], "z");

        Assert.Null(frame.Name);
        Assert.Equal(["a", "b"], frame.Select(static column => column.Name));
    }

    [Fact]
    public void Create_WithColumns_SharesTheSeriesAndCopiesTheArray()
    {
        var a = ReadOnlySeries.Create([1, 2], "a");
        var b = ReadOnlySeries.Create([1.5, 2.5]);
        ReadOnlySeries[] columns = [a, b];

        var frame = ReadOnlyDataFrame.Create(columns);
        columns[0] = ReadOnlySeries.Create([9, 9], "z");

        Assert.Null(frame.Name);
        Assert.Equal([a, b], frame);
        Assert.Null(b.Name);
        Assert.Equal([a, b], ReadOnlyDataFrame.Create(a, b));
        Assert.Same(a, Assert.Single(ReadOnlyDataFrame.Create(a)));
        Assert.Empty(ReadOnlyDataFrame.Create());
    }

    [Fact]
    public void Create_WithColumns_RejectsANullColumnAndColumnsOfDifferentLengths()
    {
        var a = ReadOnlySeries.Create([1, 2], "a");

        _ = Assert.Throws<ArgumentNullException>("columns", () => ReadOnlyDataFrame.Create(a, null!));
        _ = Assert.Throws<NumericsArgumentException>(
            () => ReadOnlyDataFrame.Create(a, ReadOnlySeries.Create([1, 2, 3])));
    }

    [Fact]
    public void Create_AcceptsEveryKindOfColumnList()
    {
        // An overload can make a call ambiguous, or choose another method for it, so this has one call of each form.
        var a = ReadOnlySeries.Create([1, 2], "a");
        var b = ReadOnlySeries.Create([1.5, 2.5], "b");
        ReadOnlySeries[] columns = [a, b];
        ReadOnlySeries<int>[] sameType = [a, a];
        List<ReadOnlySeries> list = [a, b];
        ReadOnlySeries[]? none = null;
        ReadOnlyDataFrame expression = [a, b];

        Assert.Equal([a, b], expression);
        Assert.Equal([a, b], ReadOnlyDataFrame.Create([a, b]));
        Assert.Equal([a, b], ReadOnlyDataFrame.Create([.. list]));
        Assert.Equal([a, b], ReadOnlyDataFrame.Create(list.ToArray()));
        Assert.Equal([a, b], ReadOnlyDataFrame.Create(columns: columns));
        Assert.Equal([a, b], ReadOnlyDataFrame.Create(columns.AsSpan()));
        Assert.Equal([a, a], ReadOnlyDataFrame.Create(sameType));
        Assert.Empty(ReadOnlyDataFrame.Create([]));
        Assert.Empty(ReadOnlyDataFrame.Create(none));
        Assert.Empty(ReadOnlyDataFrame.Create(null));
        Assert.Empty(ReadOnlyDataFrame.Create(default));
    }

    [Fact]
    public void Indexer_OutOfRange_ThrowsArgumentOutOfRangeException()
    {
        var frame = ReadOnlyDataFrame.Create([ReadOnlySeries.Create([1, 2], "a")]);

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => frame[-1]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => frame[1]);
    }

    [Fact]
    public void NonGenericEnumerator_YieldsTheColumnsInOrder()
    {
        var a = ReadOnlySeries.Create([1, 2], "a");
        var b = ReadOnlySeries.Create([3, 4], "b");
        var frame = ReadOnlyDataFrame.Create([a, b]);

        var columns = CoverageDataEnumeration.NonGeneric<ReadOnlySeries>(frame);

        Assert.Equal(2, columns.Length);
        Assert.Same(a, columns[0]);
        Assert.Same(b, columns[1]);
    }

    [Fact]
    public void ReadOnlyInterface_ExposesTheSameColumns()
    {
        var a = ReadOnlySeries.Create([1, 2], "a");
        var b = ReadOnlySeries.Create([3.5, 4.5], "b");
        IReadOnlyDataFrame frame = new ReadOnlyDataFrame([a, b], "frame");

        Assert.Equal("frame", frame.Name);
        Assert.Equal(2, frame.Count);
        Assert.Same(a, frame[0]);
        Assert.Same(b, frame["b"]);
        Assert.Null(frame["missing"]);
        Assert.Equal([a, b], frame.GetReadOnlySeriesEnumerable());
        Assert.True(frame.TryGetSeries("a", out var found));
        Assert.Same(a, found);
        Assert.False(frame.TryGetSeries("missing", out var missing));
        Assert.Null(missing);
    }

    [Fact]
    public void GetRequiredNamedSeries_ValidatesItsArguments()
    {
        var a = ReadOnlySeries.Create([1, 2], "a");
        var frame = ReadOnlyDataFrame.Create([a]);

        Assert.Same(a, frame.GetRequiredNamedSeries("a"));

        var ex = Assert.Throws<KeyNotFoundException>(() => frame.GetRequiredNamedSeries("missing"));
        Assert.Contains("'missing'", ex.Message, StringComparison.Ordinal);

        _ = Assert.Throws<ArgumentNullException>(() => ((ReadOnlyDataFrame)null!).GetRequiredNamedSeries("a"));
        _ = Assert.Throws<ArgumentNullException>(() => frame.GetRequiredNamedSeries(null!));
        _ = Assert.Throws<ArgumentException>(() => frame.GetRequiredNamedSeries(" "));
        _ = Assert.Throws<ArgumentNullException>(() => ((ReadOnlyDataFrame)null!).GetRequiredNamedSeriesWithElementType<int>("a"));
        _ = Assert.Throws<ArgumentException>(() => frame.GetRequiredNamedSeriesWithElementType<int>(string.Empty));
    }

    [Fact]
    public void Resample_UsesTheNamedDateAndValueColumns()
    {
        DateTimeOffset[] dates =
        [
            new(2024, 3, 1, 8, 0, 0, TimeSpan.Zero),
            new(2024, 3, 1, 20, 0, 0, TimeSpan.Zero),
            new(2024, 3, 2, 8, 0, 0, TimeSpan.Zero),
        ];
        var frame = ReadOnlyDataFrame.Create(
        [
            ReadOnlySeries.Create(dates, "when"),
            ReadOnlySeries.Create([1.0, 2.0, 10.0], "amount"),
            ReadOnlySeries.Create(["a", "b", "c"], "label"),
        ]);

        var mean = frame.Resample<double>("when", "amount", ResamplingFrequency.Daily);
        var sum = frame.Resample<double>("when", "amount", ResamplingFrequency.Monthly, ResamplingMethod.Sum);

        DateTimeOffset[] days = [new(2024, 3, 1, 0, 0, 0, TimeSpan.Zero), new(2024, 3, 2, 0, 0, 0, TimeSpan.Zero)];
        Assert.Equal(days, mean.GetRequiredNamedSeriesWithElementType<DateTimeOffset>(Resampler.PeriodSeriesName).AsReadOnlySpan().ToArray());
        Assert.Equal([1.5, 10.0], mean.GetRequiredNamedSeriesWithElementType<double>(Resampler.ValueSeriesName).AsReadOnlySpan().ToArray());
        Assert.Equal([13.0], sum.GetRequiredNamedSeriesWithElementType<double>(Resampler.ValueSeriesName).AsReadOnlySpan().ToArray());
    }

    [Fact]
    public void Resample_RejectsANullFrameAMissingColumnAndAColumnOfAnotherType()
    {
        var frame = ReadOnlyDataFrame.Create(
        [
            ReadOnlySeries.Create([DateTimeOffset.UnixEpoch], "when"),
            ReadOnlySeries.Create([1.0], "amount"),
        ]);

        _ = Assert.Throws<ArgumentNullException>(
            () => ((ReadOnlyDataFrame)null!).Resample<double>("when", "amount", ResamplingFrequency.Daily));
        _ = Assert.Throws<KeyNotFoundException>(() => frame.Resample<double>("missing", "amount", ResamplingFrequency.Daily));
        _ = Assert.Throws<KeyNotFoundException>(() => frame.Resample<double>("when", "missing", ResamplingFrequency.Daily));
        _ = Assert.Throws<InvalidDataException>(() => frame.Resample<int>("when", "amount", ResamplingFrequency.Daily));
        _ = Assert.Throws<InvalidDataException>(() => frame.Resample<double>("amount", "amount", ResamplingFrequency.Daily));
    }
}
