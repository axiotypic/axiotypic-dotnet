// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Apache.Arrow;
using Apache.Arrow.Types;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Arrow;

internal static class ColumnTypes
{
    private static readonly Dictionary<SeriesDataType, ColumnCodec> s_codecs = [];
    private static readonly Dictionary<(ArrowTypeId, bool), ColumnCodec> s_defaults = [];

    // Bind every closed generic type here so trimming and Native AOT see the same conversions.
    static ColumnTypes()
    {
        Integer<sbyte>(ArrowTypeId.Int8, () => ValueWriter.Primitive(new Int8Array.Builder()));
        Integer<byte>(ArrowTypeId.UInt8, () => ValueWriter.Primitive(new UInt8Array.Builder()));
        Integer<short>(ArrowTypeId.Int16, () => ValueWriter.Primitive(new Int16Array.Builder()));
        Integer<ushort>(ArrowTypeId.UInt16, () => ValueWriter.Primitive(new UInt16Array.Builder()));
        Integer<int>(ArrowTypeId.Int32, () => ValueWriter.Primitive(new Int32Array.Builder()));
        Integer<uint>(ArrowTypeId.UInt32, () => ValueWriter.Primitive(new UInt32Array.Builder()));
        Integer<long>(ArrowTypeId.Int64, () => ValueWriter.Primitive(new Int64Array.Builder()));
        Integer<ulong>(ArrowTypeId.UInt64, () => ValueWriter.Primitive(new UInt64Array.Builder()));
        Float<Half>(ArrowTypeId.HalfFloat, () => ValueWriter.Primitive(new HalfFloatArray.Builder()));
        Float<float>(ArrowTypeId.Float, () => ValueWriter.Primitive(new FloatArray.Builder()));
        Float<double>(ArrowTypeId.Double, () => ValueWriter.Primitive(new DoubleArray.Builder()));
        Integer<DateTime64>(ArrowTypeId.Timestamp,
            () => ValueWriter.Fixed<DateTime64, long>(new TimestampType(TimeUnit.Millisecond, "UTC"), t => t.TotalMilliseconds),
            (a, i) => new DateTime64(((TimestampArray)a).Values[i]));
        Value<bool>(ArrowTypeId.Boolean, (a, i) => ((BooleanArray)a).GetValue(i)!.Value,
            _ => ValueWriter.Primitive(new BooleanArray.Builder()));
        Value<char>(ArrowTypeId.String, (a, i) => char.Parse(ReadText(a, i)), _ => ValueWriter.Text<char>(c => c.ToString()));
        Value<string>(ArrowTypeId.String, ReadText, _ => ValueWriter.Text<string>(s => s));
        Value<decimal>(ArrowTypeId.Decimal128, DecimalValues.Read, DecimalValues.Writer);
        Value<DateOnly>(ArrowTypeId.Date32, TemporalValues.ReadDate, _ => TemporalValues.Dates());
        Value<DateTimeOffset>(ArrowTypeId.Timestamp, TemporalValues.ReadOffset, TemporalValues.Offsets);
        Value<DateTime>(ArrowTypeId.Timestamp, TemporalValues.ReadTime, TemporalValues.Times);
    }

    private static string ReadText(IArrowArray array, int index) => array is LargeStringArray large
        ? large.GetString(index, ArrowFrame.Utf8)
        : ((StringArray)array).GetString(index, ArrowFrame.Utf8);

    private static void Integer<T>(ArrowTypeId id, Func<ValueWriter<T>> writer, Func<IArrowArray, int, T>? read = null)
        where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
    {
        Register<T, NaInt<T>>(id, read ?? ((a, i) => ((PrimitiveArray<T>)a).Values[i]), _ => writer(),
            value => value == T.MaxValue
                ? throw new InvalidDataException($"The maximum value {value} is reserved for NA. Use a wider type.")
                : new NaInt<T>(value),
            value => (T)value, NaInt<T>.Na);
    }

    private static void Float<T>(ArrowTypeId id, Func<ValueWriter<T>> writer)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        Register<T, NaFloat<T>>(id, (a, i) => ((PrimitiveArray<T>)a).Values[i], _ => writer(),
            value => value, value => value, NaFloat<T>.Na, T.NaN);
    }

    private static void Value<T>(ArrowTypeId id, Func<IArrowArray, int, T> read, Func<IEnumerable<T>, ValueWriter<T>> writer)
        where T : IEquatable<T>, IComparable<T>, ISpanParsable<T> =>
        Register<T, NaValue<T>>(id, read, writer, value => value, value => value.Value, default);

    private static void Register<T, TNa>(ArrowTypeId id, Func<IArrowArray, int, T> read, Func<IEnumerable<T>, ValueWriter<T>> writer,
        Func<T, TNa> wrap, Func<TNa, T> unwrap, TNa missing, T plainMissing = default!)
        where T : IEquatable<T>
        where TNa : IEquatable<TNa>
    {
        Add(new ColumnCodec<T, T>(id, read, writer, value => value, value => value, plainMissing));
        Add(new ColumnCodec<TNa, T>(id, read, writer, wrap, unwrap, missing));

        static void Add(ColumnCodec codec)
        {
            s_codecs.Add(codec.Type, codec);
            // Character and instant types require metadata or a time zone. Do not let
            // the order of registrations decide what unmarked fields mean.
            if (codec.Type is not (SeriesDataType.Char or SeriesDataType.NaChar
                or SeriesDataType.DateTime64 or SeriesDataType.NaDateTime64
                or SeriesDataType.DateTimeOffset or SeriesDataType.NaDateTimeOffset))
            {
                s_defaults.Add((codec.Id, Series.IsNullableType(codec.Type)), codec);
            }
        }
    }

    internal static ColumnCodec For(SeriesDataType type) => s_codecs.TryGetValue(type, out var codec)
        ? codec : throw new InvalidDataException($"The series type {type} has no Arrow mapping.");

    internal static ColumnCodec For(Field field)
    {
        var type = field.DataType is DictionaryType dictionary ? dictionary.ValueType : field.DataType;
        // The reader accepts a second form of these two types. The writer never uses it.
        var id = type.TypeId switch
        {
            ArrowTypeId.Date64 => ArrowTypeId.Date32,
            ArrowTypeId.LargeString => ArrowTypeId.String,
            _ => type.TypeId,
        };
        var tag = field.Metadata?.GetValueOrDefault(ArrowFrame.TypeKey);
        ColumnCodec? codec;
        if (tag is not null)
        {
            if (!Series.TryGetDataType(tag, out var seriesType) || !s_codecs.TryGetValue(seriesType, out codec)
                || codec.Id != id || (Series.IsNullableType(seriesType) && !field.IsNullable))
            {
                throw new InvalidDataException("The series type metadata does not match the Arrow field.");
            }
        }
        else if (type is TimestampType { IsTimeZoneAware: true })
        {
            codec = For(field.IsNullable ? SeriesDataType.NaDateTimeOffset : SeriesDataType.DateTimeOffset);
        }
        else if (!s_defaults.TryGetValue((id, field.IsNullable), out codec))
        {
            throw new InvalidDataException($"Unsupported Arrow type {type.TypeId}.");
        }

        if (type is Decimal128Type decimalType &&
            (decimalType.Precision is < 1 or > 38 || decimalType.Scale is < -38 or > 38))
        {
            throw new InvalidDataException("Unsupported decimal128 precision or scale.");
        }

        if (type is TimestampType time)
        {
            if (codec.Type is SeriesDataType.DateTimeOffset or SeriesDataType.NaDateTimeOffset)
            {
                _ = TemporalValues.Offset(time.Timezone);
            }
            else if (codec.Type is SeriesDataType.DateTime64 or SeriesDataType.NaDateTime64)
            {
                if (time.Unit != TimeUnit.Millisecond || time.Timezone != "UTC")
                {
                    throw new InvalidDataException("DateTime64 requires UTC milliseconds.");
                }
            }
            else if (time.IsTimeZoneAware && time.Timezone != "UTC")
            {
                throw new InvalidDataException("DateTime requires UTC or no time zone.");
            }
        }

        return codec;
    }
}
