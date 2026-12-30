// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Apache.Arrow;
using Apache.Arrow.Ipc;
using Apache.Arrow.Types;

namespace Axiotypic.DataFrames.Arrow.Tests;

public class LargeStringTests
{
    private static readonly NaValue<string>[] s_sites = ["A", default, "", "café", "東京"];
    private static readonly NaValue<string>[] s_grades = ["high", default, "low", "low", "medium"];

    [Theory]
    [InlineData("pandas.arrow", ArrowTypeId.LargeString)]
    [InlineData("pandas-string.arrow", ArrowTypeId.String)]
    public void AFileFromPandasGivesTheSameFrameWithEitherOffsetWidth(string name, ArrowTypeId type)
    {
        using var file = Open(name);
        using (var reader = new ArrowFileReader(file, leaveOpen: true))
        {
            Assert.Equal(type, reader.Schema.GetFieldByIndex(0).DataType.TypeId);
            Assert.Equal(type, ((DictionaryType)reader.Schema.GetFieldByIndex(1).DataType).ValueType.TypeId);
        }

        file.Position = 0;
        CheckFrame(ArrowFrame.ReadFile(file), 0, 5);
    }

    [Fact]
    public void StreamsAndBatchesAcceptLargeText()
    {
        using var file = Open("pandas.arrow");
        using var reader = new ArrowFileReader(file);
        using var stream = new MemoryStream();
        int start = 0;
        var lengths = new List<int>();
        using (var writer = new ArrowStreamWriter(stream, reader.Schema, leaveOpen: true))
        {
            while (reader.ReadNextRecordBatch() is { } batch)
            {
                using (batch)
                {
                    CheckFrame(ArrowFrame.FromRecordBatch(batch), start, batch.Length);
                    writer.WriteRecordBatch(batch);
                    start += batch.Length;
                    lengths.Add(batch.Length);
                }
            }

            writer.WriteEnd();
        }

        Assert.Equal([2, 0, 3], lengths);
        stream.Position = 0;
        CheckFrame(ArrowFrame.ReadStream(stream), 0, 5);
    }

    [Fact]
    public void AStreamWithNoBatchesKeepsATextColumn()
    {
        using var stream = new MemoryStream();
        using (var writer = new ArrowStreamWriter(stream, new Schema([new Field("site", LargeStringType.Default, true)], null), leaveOpen: true))
        {
            writer.WriteStart();
            writer.WriteEnd();
        }

        stream.Position = 0;
        Assert.Empty(ArrowFrame.ReadStream(stream).Column<NaValue<string>>("site"));
    }

    [Fact]
    public void ASliceStartsAtItsOwnOffset()
    {
        using var text = Text<long>("abbccc"u8, [0, 1, 3, 6], 3);
        using var batch = Batch(text);
        using var slice = batch.SliceShared(1, 2);
        Assert.Equal<NaValue<string>>(["bb", "ccc"], ArrowFrame.FromRecordBatch(slice).Column<NaValue<string>>("text").ToArray());
    }

    [Fact]
    public void TheWriterReturnsLargeTextAsString()
    {
        using var file = Open("pandas.arrow");
        using var batch = ArrowFrame.ToRecordBatch(ArrowFrame.ReadFile(file));
        Assert.Equal(ArrowTypeId.String, batch.Schema.GetFieldByIndex(0).DataType.TypeId);
        Assert.Equal(ArrowTypeId.String, ((DictionaryType)batch.Schema.GetFieldByIndex(1).DataType).ValueType.TypeId);
    }

    [Fact]
    public void AFieldKeepsItsSeriesTypeIfAnotherToolWidensTheOffsets()
    {
        var plain = new Dictionary<string, string> { ["axiotypic.type"] = "string" };
        var letter = new Dictionary<string, string> { ["axiotypic.type"] = "char" };
        var schema = new Schema([new Field("text", LargeStringType.Default, true, plain),
            new Field("letter", LargeStringType.Default, false, letter)], null);
        using var word = Text<long>("ab"u8, [0, 2], 1);
        using var accent = Text<long>("é"u8, [0, 2], 1);
        using var batch = new RecordBatch(schema, [word, accent], 1);
        var frame = ArrowFrame.FromRecordBatch(batch);
        Assert.Equal(["ab"], frame.Column<string>("text").ToArray());
        Assert.Equal(['é'], frame.Column<char>("letter").ToArray());
    }

    [Theory]
    [InlineData(new long[] { 0, 3 }, "offsets")]
    [InlineData(new long[] { 2, 1 }, "offsets")]
    [InlineData(new long[] { -1, 1 }, "offsets")]
    [InlineData(new long[] { 0 }, "Missing")]
    public void OffsetsThatDoNotFitTheTextAreRejected(long[] offsets, string message)
    {
        ArgumentNullException.ThrowIfNull(offsets);
        Reject<long>("ab"u8, offsets, message);
        Reject<int>("ab"u8, [.. offsets.Select(offset => (int)offset)], message);
    }

    [Fact]
    public void AnOffsetBeyondThirtyTwoBitsIsNotCutShort() => Reject<long>("ab"u8, [0, (1L << 32) + 1], "offsets");

    [Fact]
    public void InvalidUtf8IsRejected()
    {
        Reject<long>([0xC3], [0, 1], "Invalid");
        Reject<int>([0xC3], [0, 1], "Invalid");
        using var levels = Text<long>([0xC3], [0, 1], 1);
        using var codes = new Int32Array.Builder().Append(0).Build();
        using var encoded = new DictionaryArray(new DictionaryType(Int32Type.Default, LargeStringType.Default, false), codes, levels);
        Reject(encoded, "Invalid");
    }

    [Theory]
    [InlineData(new long[] { 0, 3 }, "Invalid UTF-8 offsets")]
    [InlineData(new long[] { -1, 1 }, "Invalid UTF-8 offsets")]
    [InlineData(new long[] { 0 }, "Missing UTF-8 offsets")]
    public void CategoryLevelsWithOffsetsThatDoNotFitAreRejected(long[] offsets, string message)
    {
        ArgumentNullException.ThrowIfNull(offsets);
        using var large = Text<long>("ab"u8, offsets, 1);
        using var small = Text<int>("ab"u8, [.. offsets.Select(offset => (int)offset)], 1);
        Check(large);
        Check(small);

        void Check(IArrowArray levels)
        {
            using var codes = new Int32Array.Builder().Append(0).Build();
            using var encoded = new DictionaryArray(new DictionaryType(Int32Type.Default, levels.Data.DataType, false), codes, levels);
            Reject(encoded, message);
        }
    }

    [Fact]
    public void TheStartOfASliceCountsWhenTheOffsetsAreChecked()
    {
        // The two offsets are enough for one row, but this row is the second.
        using var large = Text<long>("ab"u8, [0, 1], 1, start: 1);
        using var small = Text<int>("ab"u8, [0, 1], 1, start: 1);
        Reject(large, "Missing UTF-8 offsets");
        Reject(small, "Missing UTF-8 offsets");
    }

    [Fact]
    public void NoRowsNeedNoOffsets()
    {
        using var large = Text<long>([], [], 0);
        using var small = Text<int>([], [], 0);
        foreach (var array in new[] { large, small })
        {
            using var batch = Batch(array);
            Assert.Empty(ArrowFrame.FromRecordBatch(batch).Column<NaValue<string>>("text"));
        }
    }

    [Fact]
    public void LargeBinaryIsNotText()
    {
        using var array = new LargeBinaryArray(LargeBinaryType.Default, 1, new ArrowBuffer.Builder<long>().Append(0).Append(1).Build(),
            new ArrowBuffer(new byte[1]), ArrowBuffer.Empty);
        Reject(array, "Unsupported Arrow type LargeBinary");
    }

    [Fact]
    public void AGapNeedsANullableField()
    {
        using var large = Text<long>([], [0, 0], 1, nulls: 1);
        using var small = Text<int>([], [0, 0], 1, nulls: 1);
        Check(large);
        Check(small);

        static void Check(IArrowArray gap)
        {
            using var batch = new RecordBatch(new Schema([new Field("text", gap.Data.DataType, false)], null), [gap], 1);
            var error = Assert.Throws<InvalidDataException>(() => ArrowFrame.FromRecordBatch(batch));
            Assert.Contains("nulls", error.Message, StringComparison.Ordinal);
        }
    }

    private static void Reject<T>(ReadOnlySpan<byte> bytes, T[] offsets, string message) where T : struct
    {
        using var array = Text(bytes, offsets, 1);
        Reject(array, message);
    }

    private static void Reject(IArrowArray array, string message)
    {
        using var batch = Batch(array);
        var error = Assert.Throws<InvalidDataException>(() => ArrowFrame.FromRecordBatch(batch));
        Assert.Contains("Field 0 'text'", error.Message, StringComparison.Ordinal);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    private static void CheckFrame(ReadOnlyDataFrame frame, int start, int length)
    {
        Assert.Equal(s_sites.AsSpan(start, length), frame.Column<NaValue<string>>("site").AsReadOnlySpan());
        var grade = Assert.IsType<ReadOnlySeries<NaValue<string>>>(frame["grade"]);
        Assert.Equal(s_grades.AsSpan(start, length), grade.AsReadOnlySpan());
        Assert.True(grade.Categories.IsOrdered);
        Assert.Equal<NaValue<string>>(["low", "medium", "high", "top"], grade.Categories.ToArray());
    }

    private static RecordBatch Batch(IArrowArray array) =>
        new(new Schema([new Field("text", array.Data.DataType, true)], null), [array], array.Length);

    private static IArrowArray Text<T>(ReadOnlySpan<byte> bytes, T[] offsets, int length, int nulls = 0, int start = 0)
        where T : struct
    {
        // A gap needs a bitmap with no bit set.
        var validity = nulls == 0 ? ArrowBuffer.Empty : new ArrowBuffer(new byte[1]);
        // Arrow's own builder pads its buffer with zeros, which would hide an offset that is missing. It also frees its
        // memory with the buffer, so a slice of that memory must not outlive it.
        var starts = new ArrowBuffer(offsets.SelectMany(offset => offset is long wide
            ? BitConverter.GetBytes(wide)
            : BitConverter.GetBytes((int)(object)offset)).ToArray());
        var text = new ArrowBuffer(bytes.ToArray());
        return typeof(T) == typeof(long)
            ? new LargeStringArray(length, starts, text, validity, nulls, start)
            : new StringArray(length, starts, text, validity, nulls, start);
    }

    private static FileStream Open(string name) => File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
}
