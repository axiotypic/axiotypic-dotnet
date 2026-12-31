// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using Apache.Arrow;
using Apache.Arrow.Ipc;
using Apache.Arrow.Types;

namespace Axiotypic.DataFrames.Arrow.Tests;

public class ConversionErrorTests
{
    [Fact]
    public void ReportsEveryFieldThatWouldLoseInformation()
    {
        using var batch = Batch(
            ("byte", new UInt8Array.Builder().Append(255).AppendNull().Build()),
            ("float", new DoubleArray.Builder().Append(double.NaN).AppendNull().Build()),
            ("nested", new ListArray.Builder(Int32Type.Default).AppendNull().AppendNull().Build()),
            ("other", new Int32Array.Builder().Append(3).Append(4).Build()));
        var error = Assert.Throws<InvalidDataException>(() => ArrowFrame.FromRecordBatch(batch));
        Assert.Contains("'byte'", error.Message, StringComparison.Ordinal);
        Assert.Contains("255", error.Message, StringComparison.Ordinal);
        Assert.Contains("'float'", error.Message, StringComparison.Ordinal);
        Assert.Contains("NaN", error.Message, StringComparison.Ordinal);
        Assert.Contains("'nested'", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("'other'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AMaximumAndAGapInSeparateBatchesStillConflict()
    {
        using var first = Batch(("count", new UInt8Array.Builder().Append(255).Build()));
        using var second = Batch(("count", new UInt8Array.Builder().AppendNull().Build()));
        using var stream = new MemoryStream();
        using (var writer = new ArrowStreamWriter(stream, first.Schema, leaveOpen: true))
        {
            writer.WriteRecordBatch(first);
            writer.WriteRecordBatch(second);
            writer.WriteEnd();
        }

        stream.Position = 0;
        var error = Assert.Throws<InvalidDataException>(() => ArrowFrame.ReadStream(stream));
        Assert.Contains("255", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DoesNotWriteAPartialFileWhenColumnsDoNotFit()
    {
        var categories = new ReadOnlyCategorySet<string>(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "yes" });
        ReadOnlyDataFrame frame = [
            new ReadOnlySeries<Int128>([1, 2], "signed"),
            new ReadOnlySeries<UInt128>([1, 2], "unsigned"),
            new ReadOnlySeries<string>(["yes", "yes"], "response", categories),
            new ReadOnlySeries<decimal>([decimal.MaxValue, 0.00000000001m], "amount"),
            new ReadOnlySeries<DateTime>([DateTime.UnixEpoch, DateTime.MinValue], "kind"),
            new ReadOnlySeries<DateTimeOffset>([DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.ToOffset(TimeSpan.FromHours(1))], "offset"),
            new ReadOnlySeries<char>(['a', '\ud800'], "text")
        ];
        using var destination = new MemoryStream();
        var error = Assert.Throws<InvalidDataException>(() => ArrowFrame.WriteFile(frame, destination));
        Assert.Equal(0, destination.Length);
        foreach (var column in frame)
        {
            Assert.Contains($"'{column.Name}'", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void RejectsSubTickTimesNamedZonesPartialDaysAndExcessPrecision()
    {
        var invalidTime = new TimestampType(TimeUnit.Nanosecond, "UTC");
        var namedZone = new TimestampType(TimeUnit.Second, "America/New_York");
        using var batch = Batch(
            ("tick", new TimestampArray(invalidTime, Buffer(1), ArrowBuffer.Empty, 1, 0, 0)),
            ("zone", new TimestampArray(namedZone, Buffer(0), ArrowBuffer.Empty, 1, 0, 0)),
            ("day", new Date64Array(Buffer(1), ArrowBuffer.Empty, 1, 0, 0)),
            ("large", new Decimal128Array.Builder(new Decimal128Type(38, 0)).Append("99999999999999999999999999999999999999").Build()),
            ("small", new Decimal128Array.Builder(new Decimal128Type(38, 29)).Append("0.00000000000000000000000000001").Build()));
        var error = Assert.Throws<InvalidDataException>(() => ArrowFrame.FromRecordBatch(batch));
        foreach (var field in batch.Schema.FieldsList)
        {
            Assert.Contains($"'{field.Name}'", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void RejectsInvalidDictionaryIndicesAndLevels()
    {
        using var batch = Batch(
            ("negative", Dictionary(StringType.Default, new StringArray.Builder().Append("a").Build(), -1)),
            ("past", Dictionary(StringType.Default, new StringArray.Builder().Append("a").Build(), 1)),
            ("duplicate", Dictionary(StringType.Default, new StringArray.Builder().Append("a").Append("a").Build())),
            ("null", Dictionary(StringType.Default, new StringArray.Builder().AppendNull().Build())));
        var error = Assert.Throws<InvalidDataException>(() => ArrowFrame.FromRecordBatch(batch));
        foreach (var field in batch.Schema.FieldsList)
        {
            Assert.Contains($"'{field.Name}'", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void APlainStringDictionaryCannotStoreANullIndex()
    {
        var metadata = new Dictionary<string, string> { ["axiotypic.type"] = "string" };
        using var batch = Batch(metadata, ("grade", Dictionary(StringType.Default, new StringArray.Builder().Append("A").Build(), null)));
        Assert.Throws<InvalidDataException>(() => ArrowFrame.FromRecordBatch(batch));
    }

    [Fact]
    public void RejectsDictionaryLevelsWithADifferentScaleOrTimeUnit()
    {
        var amounts = new Decimal128Array.Builder(new Decimal128Type(4, 2)).Append("1.25").Build();
        var instants = new TimestampArray.Builder(new TimestampType(TimeUnit.Second, "UTC"))
            .Append(DateTimeOffset.UnixEpoch.AddSeconds(1)).Build();
        using var batch = Batch(
            ("amount", Dictionary(new Decimal128Type(4, 0), amounts)),
            ("instant", Dictionary(new TimestampType(TimeUnit.Millisecond, "UTC"), instants)));
        var error = Assert.Throws<InvalidDataException>(() => ArrowFrame.FromRecordBatch(batch));
        Assert.Contains("'amount'", error.Message, StringComparison.Ordinal);
        Assert.Contains("'instant'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CategoriesCannotChangeAnOffsetOrTheSignOfZero()
    {
        var utc = DateTimeOffset.UnixEpoch;
        ReadOnlyDataFrame frame = [
            new ReadOnlySeries<DateTimeOffset>([utc], "instant", [utc.ToOffset(TimeSpan.FromHours(1))]),
            new ReadOnlySeries<float>([-0f], "signed", [0f])
        ];
        var error = Assert.Throws<InvalidDataException>(() => ArrowFrame.ToRecordBatch(frame));
        Assert.Contains("'instant'", error.Message, StringComparison.Ordinal);
        Assert.Contains("'signed'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RefusesANullCountThatContradictsTheValidityBitmap()
    {
        var values = new ArrowBuffer.Builder<int>().Append(9).Build();
        var bitmap = new ArrowBuffer(new byte[1]);
        using var batch = Batch(("value", new Int32Array(values, bitmap, 1, 0, 0)));
        var error = Assert.Throws<InvalidDataException>(() => ArrowFrame.FromRecordBatch(batch));
        Assert.Contains("bitmap", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsBadTextOffsetsAndShortValueBuffers()
    {
        var offsets = new ArrowBuffer.Builder<int>().Append(0).Append(10).Build();
        var text = new StringArray(1, offsets, new ArrowBuffer(new byte[1]), ArrowBuffer.Empty);
        var number = new Int32Array(ArrowBuffer.Empty, ArrowBuffer.Empty, 1, 0, 0);
        using var batch = Batch(("text", text), ("number", number));
        var error = Assert.Throws<InvalidDataException>(() => ArrowFrame.FromRecordBatch(batch));
        Assert.Contains("'text'", error.Message, StringComparison.Ordinal);
        Assert.Contains("'number'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsAnInvalidFrameNameBeforeWriting()
    {
        var frame = new ReadOnlyDataFrame([new ReadOnlySeries<int>([1], "id")], "\ud800");
        using var destination = new MemoryStream();
        Assert.Throws<InvalidDataException>(() => ArrowFrame.WriteStream(frame, destination));
        Assert.Equal(0, destination.Length);
    }

    [Theory]
    [InlineData("id", "true")]
    [InlineData("id", "false")]
    [InlineData("", "unknown")]
    public void AnInvalidUnnamedMarkerCannotEraseAFieldName(string name, string marker)
    {
        var metadata = new Dictionary<string, string> { ["axiotypic.unnamed"] = marker };
        var schema = new Schema([new Field(name, Int32Type.Default, false, metadata)], null);
        using var batch = new RecordBatch(schema, [new Int32Array.Builder().Append(1).Build()], 1);
        var error = Assert.Throws<InvalidDataException>(() => ArrowFrame.FromRecordBatch(batch));
        Assert.Contains("axiotypic.unnamed", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsBadLabelsAndTypeMetadata()
    {
        var array = new Int32Array.Builder().Append(1).Build();
        var type = new Dictionary<string, string> { ["axiotypic.type"] = "string" };
        var labels = new Dictionary<string, string> { ["axiotypic.labels.v1"] = "{}" };
        var schema = new Schema([new Field("x", Int32Type.Default, false, type), new Field("y", Int32Type.Default, false, labels)], null);
        using var batch = new RecordBatch(schema, [array, new Int32Array.Builder().Append(2).Build()], 1);
        var error = Assert.Throws<InvalidDataException>(() => ArrowFrame.FromRecordBatch(batch));
        Assert.Contains("'x'", error.Message, StringComparison.Ordinal);
        Assert.Contains("'y'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RefusesShortInputsAndMalformedFooters()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "python.arrow"));
        foreach (int length in new[] { 0, 5, 8, 15, 100, bytes.Length / 2, bytes.Length - 1 })
        {
            using var file = new MemoryStream(bytes, 0, length);
            Assert.Throws<InvalidDataException>(() => ArrowFrame.ReadFile(file));
        }

        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(^10), int.MaxValue);
        using var malformed = new MemoryStream(bytes);
        Assert.Throws<InvalidDataException>(() => ArrowFrame.ReadFile(malformed));
    }

    [Fact]
    public void ChecksLimitsBeforeReadingThePayload()
    {
        using var oversized = new MemoryStream([255, 255, 255, 255, 255, 255, 255, 127, 42]);
        Assert.Throws<InvalidDataException>(() => ArrowFrame.ReadStream(oversized));
        Assert.Equal(8, oversized.Position);
        using var huge = new RecordBatch(new Schema([new Field("id", Int32Type.Default, true)], null),
            [new Int32Array.Builder().Build()], int.MaxValue);
        Assert.Throws<InvalidDataException>(() => ArrowFrame.FromRecordBatch(huge));
    }

    private static RecordBatch Batch(params (string Name, IArrowArray Array)[] fields) => Batch(null, fields);

    private static RecordBatch Batch(Dictionary<string, string>? metadata, params (string Name, IArrowArray Array)[] fields)
    {
        var schema = new Schema(fields.Select(f => new Field(f.Name, f.Array.Data.DataType, true, metadata)), null);
        return new RecordBatch(schema, fields.Select(f => f.Array), fields[0].Array.Length);
    }

    private static ArrowBuffer Buffer(long value) => new ArrowBuffer.Builder<long>().Append(value).Build();

    private static DictionaryArray Dictionary(IArrowType declared, IArrowArray levels, int? index = 0) =>
        new(new DictionaryType(Int32Type.Default, declared, false), new Int32Array.Builder().Append(index).Build(), levels);
}
