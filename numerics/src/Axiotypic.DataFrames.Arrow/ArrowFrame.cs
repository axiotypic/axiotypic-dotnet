// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text;
using System.Text.Json;
using Apache.Arrow;
using Apache.Arrow.Types;

namespace Axiotypic.DataFrames.Arrow;

/// <summary>Copies typed data between an Axiotypic frame and Apache Arrow.</summary>
/// <remarks>
/// Input is limited to 4,096 fields, 16,777,216 rows, 33,554,432 cells and 1,048,576 levels per dictionary.
/// The IPC readers accept up to 256 MiB of uncompressed input. See the package README for type and metadata rules.
/// </remarks>
public static partial class ArrowFrame
{
    internal const int MaxLevels = 1 << 20;
    internal const int MaxFields = 4096;
    internal const int MaxRows = 1 << 24;
    internal const string LabelsKey = "axiotypic.labels.v1";
    internal const string TypeKey = "axiotypic.type";
    internal const string UnnamedKey = "axiotypic.unnamed";
    private const string NameKey = "axiotypic.name";
    internal static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Copies the columns of <paramref name="frame"/> into a batch. The caller owns and must dispose the batch.</summary>
    /// <exception cref="ArgumentNullException">The frame is null.</exception>
    /// <exception cref="InvalidDataException">One or more fields cannot be represented exactly.</exception>
    public static RecordBatch ToRecordBatch(ReadOnlyDataFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        Dictionary<string, string>? names = null;
        if (frame.Name is { } name)
        {
            try
            {
                _ = Utf8.GetByteCount(name);
            }
            catch (EncoderFallbackException error)
            {
                throw new InvalidDataException("The frame name contains a lone surrogate.", error);
            }

            names = new() { [NameKey] = name };
        }

        var arrays = new IArrowArray[frame.Count];
        var fields = new Field[frame.Count];
        var errors = new List<string>();
        try
        {
            for (int i = 0; i < frame.Count; i++)
            {
                var source = frame[i];
                try
                {
                    var metadata = new Dictionary<string, string> { [TypeKey] = Series.GetDataTypeLabel(source.DataType) };
                    if (source.Name is null)
                    {
                        metadata.Add(UnnamedKey, "true");
                    }
                    else
                    {
                        _ = Utf8.GetByteCount(source.Name);
                    }

                    var array = ColumnTypes.For(source.DataType).Write(source, metadata);
                    arrays[i] = array;
                    bool nullable = source.IsNullable || source.DataType is SeriesDataType.String or
                        SeriesDataType.Float16 or SeriesDataType.Float32 or SeriesDataType.Float64;
                    fields[i] = new Field(source.Name ?? string.Empty, array.Data.DataType, nullable, metadata);
                }
                catch (Exception ex) when (IsFieldError(ex))
                {
                    errors.Add(Describe(i, source.Name, ex));
                }
            }

            ThrowIfErrors(errors);
            return new RecordBatch(new Schema(fields, names), arrays, frame.RowCount);
        }
        catch
        {
            foreach (var array in arrays)
            {
                array?.Dispose();
            }

            throw;
        }
    }

    /// <summary>Copies a batch into a frame that remains valid after the caller disposes the batch.</summary>
    /// <exception cref="ArgumentNullException">The batch is null.</exception>
    /// <exception cref="InvalidDataException">The batch exceeds a limit or contains incompatible fields.</exception>
    public static ReadOnlyDataFrame FromRecordBatch(RecordBatch batch)
    {
        ArgumentNullException.ThrowIfNull(batch);
        return Copy(batch.Schema, [batch]);
    }

    private static ReadOnlyDataFrame Copy(Schema schema, IReadOnlyList<RecordBatch> batches)
    {
        int count = schema.FieldsList.Count;
        int length = 0;
        foreach (var batch in batches)
        {
            if (batch.ColumnCount != count || batch.Length < 0 || batch.Length > MaxRows - length)
            {
                throw new InvalidDataException("The batch width differs from its schema or the input exceeds the row limit.");
            }

            length += batch.Length;
        }

        CheckSize(count, length);
        var columns = new ReadOnlySeries[count];
        var errors = new List<string>();
        for (int i = 0; i < count; i++)
        {
            var field = schema.GetFieldByIndex(i);
            try
            {
                var codec = ColumnTypes.For(field);
                foreach (var batch in batches)
                {
                    var array = batch.Column(i);
                    if (array.Length != batch.Length || !SameType(field.DataType, array.Data.DataType))
                    {
                        throw new InvalidDataException("The array length or type differs from its schema.");
                    }

                    if (array is DictionaryArray encoded)
                    {
                        // The outer type alone does not guarantee that the levels use the declared scale or time unit.
                        var type = (DictionaryType)field.DataType;
                        if (!SameType(type.ValueType, encoded.Dictionary.Data.DataType))
                        {
                            throw new InvalidDataException("The dictionary levels differ in type from the field.");
                        }

                        array = encoded.Indices;
                    }

                    CheckBuffers(array);
                }

                columns[i] = codec.Read(field, batches, i, length);
            }
            catch (Exception ex) when (IsFieldError(ex))
            {
                errors.Add(Describe(i, field.Name, ex));
            }
        }

        ThrowIfErrors(errors);
        return new ReadOnlyDataFrame([.. columns], schema.Metadata?.GetValueOrDefault(NameKey));
    }

    // Check storage before reserving a column. A short buffer must not cause a large output allocation.
    internal static void CheckBuffers(IArrowArray array)
    {
        var data = array.Data;
        long end = (long)data.Offset + data.Length;
        if (data.Offset < 0 || data.Length < 0 || end > int.MaxValue ||
            data.NullCount < -1 || data.NullCount > data.Length ||
            ((!data.Buffers[0].IsEmpty || data.NullCount > 0) && data.Buffers[0].Length * 8L < end))
        {
            throw new InvalidDataException("Invalid validity bitmap or array bounds.");
        }

        if (!data.Buffers[0].IsEmpty && data.NullCount >= 0 &&
            BitUtility.CountBits(data.Buffers[0].Span, data.Offset, data.Length) != data.Length - data.NullCount)
        {
            throw new InvalidDataException("The validity bitmap disagrees with the null count.");
        }

        if (array is StringArray or LargeStringArray)
        {
            if (data.Length == 0)
            {
                return;
            }

            int width = array is LargeStringArray ? sizeof(long) : sizeof(int);
            if ((end + 1) * width > data.Buffers[1].Length)
            {
                throw new InvalidDataException("Missing UTF-8 offsets.");
            }

            int bytes = data.Buffers[2].Length;
            bool valid = array is LargeStringArray large
                ? AreOffsets(large.ValueOffsets, bytes)
                : AreOffsets(((StringArray)array).ValueOffsets, bytes);
            if (!valid)
            {
                throw new InvalidDataException("Invalid UTF-8 offsets.");
            }
        }
        else if (data.DataType is not FixedWidthType type || end * type.BitWidth > data.Buffers[1].Length * 8L)
        {
            throw new InvalidDataException("Invalid fixed-width value buffer.");
        }
    }

    private static bool AreOffsets<T>(ReadOnlySpan<T> offsets, T bytes) where T : struct, IBinaryInteger<T>
    {
        var previous = T.Zero;
        foreach (var offset in offsets)
        {
            if (offset < previous || offset > bytes)
            {
                return false;
            }

            previous = offset;
        }

        return true;
    }

    internal static void CheckSize(int count, long length)
    {
        if (count is < 0 or > MaxFields || length is < 0 or > MaxRows || length * count > 1 << 25
            || (count == 0 && length != 0))
        {
            throw new InvalidDataException("Invalid frame dimensions or the input exceeds the field, row or cell limit.");
        }
    }

    private static bool SameType(IArrowType expected, IArrowType actual) => expected.TypeId == actual.TypeId && expected switch
    {
        Decimal128Type d => actual is Decimal128Type other && d.Scale == other.Scale && d.Precision == other.Precision,
        TimestampType t => actual is TimestampType other && t.Unit == other.Unit && t.Timezone == other.Timezone,
        DictionaryType d => actual is DictionaryType other && d.Ordered == other.Ordered &&
            d.IndexType.TypeId == other.IndexType.TypeId && SameType(d.ValueType, other.ValueType),
        _ => true,
    };

    private static bool IsFieldError(Exception ex) =>
        ex is InvalidDataException or ArgumentException or OverflowException or IndexOutOfRangeException
            or InvalidCastException or KeyNotFoundException or JsonException or FormatException or NotSupportedException;

    private static string Describe(int index, string? name, Exception ex)
    {
        var field = name is null ? string.Empty : JsonEncodedText.Encode(name.AsSpan(0, Math.Min(name.Length, 128))).ToString();
        var reason = ex switch
        {
            InvalidDataException => ex.Message,
            OverflowException => "Numeric overflow during conversion.",
            JsonException => "Invalid value labels.",
            _ => "Invalid array, value or metadata.",
        };
        return $"Field {index} '{field}': {reason}";
    }

    private static void ThrowIfErrors(List<string> errors)
    {
        if (errors.Count > 0)
        {
            throw new InvalidDataException(string.Join(Environment.NewLine, errors));
        }
    }
}
