// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Apache.Arrow.Ipc;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Arrow.Tests;

public class RoundTripTests
{
    [Fact]
    public void ReadsTwoBatchesWrittenByPython()
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "python.arrow"));
        var frame = ArrowFrame.ReadFile(file);
        Assert.True(file.CanRead);
        Assert.Equal(3, frame.RowCount);
        Assert.Equal(7, frame.ColumnCount);
        Check<NaInt<long>>(frame, "id", 1, NaInt<long>.Na, -2);
        Check<NaFloat<double>>(frame, "score", 0.25, NaFloat<double>.Na, -1.5);
        Check<NaValue<string>>(frame, "name", "café", "", default);
        Check<NaValue<DateOnly>>(frame, "visit", new DateOnly(1960, 1, 1), default, new DateOnly(2024, 2, 29));
        Check<NaValue<decimal>>(frame, "amount", 1.2m, default, -3.4m);
        Check<NaValue<DateTimeOffset>>(frame, "instant", DateTimeOffset.UnixEpoch.AddTicks(-1), default,
            DateTimeOffset.UnixEpoch.AddTicks(12));
        var grade = Check<NaValue<string>>(frame, "grade", "high", default, "low");
        Assert.True(grade.IsOrdinal);
        Assert.Equal("medium", grade.Categories[1].Value);
    }

    [Fact]
    public void CopiesAllTypesWithNoGapsSomeGapsAndOnlyGaps()
    {
        var utc = DateTime.UnixEpoch.AddTicks(-1);
        var localTime = new DateTimeOffset(utc).ToOffset(TimeSpan.FromMinutes(330));
        CheckType<sbyte, NaInt<sbyte>>(-2, -2, NaInt<sbyte>.Na);
        CheckType<byte, NaInt<byte>>(7, 7, NaInt<byte>.Na);
        CheckType<short, NaInt<short>>(-500, -500, NaInt<short>.Na);
        CheckType<ushort, NaInt<ushort>>(500, 500, NaInt<ushort>.Na);
        CheckType<int, NaInt<int>>(int.MinValue, int.MinValue, NaInt<int>.Na);
        CheckType<uint, NaInt<uint>>(99, 99, NaInt<uint>.Na);
        CheckType<long, NaInt<long>>(long.MinValue, long.MinValue, NaInt<long>.Na);
        CheckType<ulong, NaInt<ulong>>(ulong.MaxValue - 1, ulong.MaxValue - 1, NaInt<ulong>.Na);
        CheckType<Half, NaFloat<Half>>((Half)0.5, (Half)0.5, NaFloat<Half>.Na);
        CheckType<float, NaFloat<float>>(float.Epsilon, float.Epsilon, NaFloat<float>.Na);
        CheckType<double, NaFloat<double>>(double.PositiveInfinity, double.PositiveInfinity, NaFloat<double>.Na);
        CheckType<string, NaValue<string>>("東京", "東京", default);
        CheckType<char, NaValue<char>>('é', 'é', default);
        CheckType<bool, NaValue<bool>>(true, true, default);
        CheckType<decimal, NaValue<decimal>>(decimal.MaxValue, decimal.MaxValue, default);
        CheckType<DateTime64, NaInt<DateTime64>>(new(-5), new DateTime64(-5), NaInt<DateTime64>.Na);
        CheckType<DateTime, NaValue<DateTime>>(utc, utc, default);
        CheckType<DateTimeOffset, NaValue<DateTimeOffset>>(localTime, localTime, default);
        CheckType<DateOnly, NaValue<DateOnly>>(DateOnly.MinValue, DateOnly.MinValue, default);
    }

    private static void CheckType<T, TNa>(T plain, TNa present, TNa missing)
        where T : IEquatable<T>
        where TNa : IEquatable<TNa>
    {
        ReadOnlyDataFrame frame = [
            new ReadOnlySeries<T>([plain, plain], "plain"),
            new ReadOnlySeries<TNa>([present, present], "full"),
            new ReadOnlySeries<TNa>([missing, present], "some"),
            new ReadOnlySeries<TNa>([missing, missing], "none")
        ];
        var copy = RoundTrip(frame);
        Check(copy, "plain", plain, plain);
        Check(copy, "full", present, present);
        Check(copy, "some", missing, present);
        Check(copy, "none", missing, missing);
    }

    [Fact]
    public void PreservesOffsetKindScaleAndFloatingPointGaps()
    {
        var time = new DateTimeOffset(2023, 5, 1, 1, 23, 4, TimeSpan.FromMinutes(-210)).AddTicks(7);
        ReadOnlyDataFrame frame = [
            new ReadOnlySeries<DateTimeOffset>([time, time], "offset"),
            new ReadOnlySeries<DateTime>([time.DateTime, time.DateTime], "wall"),
            new ReadOnlySeries<DateTime>([time.UtcDateTime, time.UtcDateTime], "utc"),
            new ReadOnlySeries<decimal>([decimal.MinValue, 1.250000000000m], "amount"),
            new ReadOnlySeries<double>([-0d, double.NaN], "double"),
            new ReadOnlySeries<float>([float.NaN, float.NaN], "float"),
            new ReadOnlySeries<Half>([Half.NaN, (Half)1], "half")
        ];
        using var batch = ArrowFrame.ToRecordBatch(frame);
        Assert.True(batch.Column(4).IsNull(1));
        var copy = RoundTrip(frame);
        Assert.True(copy.Column<DateTimeOffset>("offset")[0].EqualsExact(time));
        Assert.Equal(DateTimeKind.Unspecified, copy.Column<DateTime>("wall")[0].Kind);
        Assert.Equal(DateTimeKind.Utc, copy.Column<DateTime>("utc")[0].Kind);
        Check(copy, "amount", decimal.MinValue, 1.25m);
        Assert.True(double.IsNegative(copy.Column<double>("double")[0]));
        Check(copy, "double", -0d, double.NaN);
        Check(copy, "float", float.NaN, float.NaN);
        Check(copy, "half", Half.NaN, (Half)1);
    }

    [Fact]
    public void PreservesNamesLabelsAndUnusedLevels()
    {
        var grade = new ReadOnlySeries<int>([2, 3, 1], "grade", ReadOnlyCategorySet.CreateOrdered(3, 2, 1),
            [new(3, "Low"), new(1, "High"), new(42, "Other")]);
        var frame = new ReadOnlyDataFrame([grade.Slice(1), new ReadOnlySeries<byte>([0, 255])], "Grades");
        var copy = RoundTrip(frame);
        Assert.Equal("Grades", copy.Name);
        Assert.Null(copy[1].Name);
        Assert.Equal(byte.MaxValue, copy.Column<byte>(1)[1]);
        var result = Check(copy, "grade", 3, 1);
        Assert.True(result.IsOrdinal);
        Assert.Equal([3, 2, 1], result.Categories.ToArray());
        Assert.Equal("High", result.ValueLabels[1]);
        Assert.Equal("Other", result.ValueLabels[42]);
    }

    [Fact]
    public void DistinguishesAnEmptyNameFromANullName()
    {
        var copy = RoundTrip([new ReadOnlySeries<int>([1], ""), new ReadOnlySeries<int>([2])]);
        Assert.Equal("", copy[0].Name);
        Assert.Null(copy[1].Name);
    }

    [Fact]
    public void AFrameAndItsBatchOwnSeparateCopiesIncludingSlices()
    {
        int[] values = [0, 1, 2, 3];
        ReadOnlyDataFrame copy;
        using (var batch = ArrowFrame.ToRecordBatch([new ReadOnlySeries<int>(values, "number")]))
        {
            values[1] = 99;
            using var slice = batch.SliceShared(1, 2);
            copy = ArrowFrame.FromRecordBatch(slice);
        }

        Check(copy, "number", 1, 2);
    }

    [Fact]
    public void KeepsEmptyFramesAndTypedEmptyColumns()
    {
        Assert.Empty(RoundTrip(ReadOnlyDataFrame.Empty));
        ReadOnlyDataFrame frame = [new ReadOnlySeries<NaInt<int>>(System.Array.Empty<NaInt<int>>(), "id")];
        var copy = RoundTrip(frame);
        Assert.Empty(copy.Column<NaInt<int>>("id"));
    }

    [Fact]
    public void CopiesSlicedTextAndDictionaryValidityAtNonzeroOffsets()
    {
        var grade = new ReadOnlySeries<NaValue<string>>(["x", default, "y", "z"], "grade",
            ReadOnlyCategorySet.CreateOrdered<NaValue<string>>("x", "y", "z"));
        using var batch = ArrowFrame.ToRecordBatch([grade, grade.WithCategories(null).WithName("text")]);
        using var slice = batch.SliceShared(1, 2);
        var copy = ArrowFrame.FromRecordBatch(slice);
        Check<NaValue<string>>(copy, "text", default, "y");
        var dictionary = Check<NaValue<string>>(copy, "grade", default, "y");
        Assert.Equal(3, dictionary.Categories.Count);
    }

    [Fact]
    public void ReadsAnEmptyStreamWithASchemaAndNoBatches()
    {
        using var batch = ArrowFrame.ToRecordBatch([new ReadOnlySeries<int>([7], "id")]);
        using var stream = new MemoryStream();
        using (var writer = new ArrowStreamWriter(stream, batch.Schema, leaveOpen: true))
        {
            writer.WriteStart();
            writer.WriteEnd();
        }

        stream.Position = 0;
        Assert.Empty(ArrowFrame.ReadStream(stream).Column<int>("id"));
    }

    [Fact]
    public void ReadsSeveralBatchesAndStopsAtTheEndOfTheStream()
    {
        using var stream = new MemoryStream();
        using var batch = ArrowFrame.ToRecordBatch([new ReadOnlySeries<int>([1, 2], "id")]);
        using (var writer = new ArrowStreamWriter(stream, batch.Schema, leaveOpen: true))
        {
            writer.WriteRecordBatch(batch);
            writer.WriteRecordBatch(batch);
            writer.WriteEnd();
        }

        ArrowFrame.WriteStream([new ReadOnlySeries<int>([3], "id")], stream);
        stream.Position = 0;
        Check(ArrowFrame.ReadStream(stream), "id", 1, 2, 1, 2);
        Check(ArrowFrame.ReadStream(stream), "id", 3);
        Assert.Equal(stream.Length, stream.Position);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void RoundTripsMoreRowsThanTheJsonLimit()
    {
        var values = new int[1_048_577];
        values[^1] = 42;
        var copy = RoundTrip([new ReadOnlySeries<int>(values, "id")]);
        Check(copy, "id", values);
    }

    internal static ReadOnlyDataFrame RoundTrip(ReadOnlyDataFrame frame)
    {
        using var file = new MemoryStream();
        ArrowFrame.WriteFile(frame, file);
        file.Position = 0;
        return ArrowFrame.ReadFile(file);
    }

    private static ReadOnlySeries<T> Check<T>(ReadOnlyDataFrame frame, string name, params T[] expected)
        where T : IEquatable<T>
    {
        var series = Assert.IsType<ReadOnlySeries<T>>(frame[name]);
        Assert.Equal(expected, series.AsReadOnlySpan());
        return series;
    }
}
