// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>Reads and writes the parts of a series, and one value, for one element type.</summary>
internal abstract class SeriesJsonCodec
{
    // Every element type that JSON supports. Naming each closed type lets trimming and native
    // compilation see it.
    private static readonly FrozenDictionary<SeriesDataType, SeriesJsonCodec> s_codecs = new SeriesJsonCodec[]
    {
        Number(static value => value.ToFloat64()),
        Number(static value => value.ToDecimal()),
        Number(static value => value.ToFloat32()),
        Number(static value => value.ToFloat16()),
        Number(static value => value.ToInt64()),
        Number(static value => value.ToUInt64()),
        Number(static value => value.ToInt32()),
        Number(static value => value.ToUInt32()),
        Number(static value => value.ToInt16()),
        Number(static value => value.ToUInt16()),
        Number(static value => value.ToInt8()),
        Number(static value => value.ToUInt8()),
        Number(static value => value.ToDateTime64()),
        new SeriesJsonCodec<DateOnly>(
            SeriesJsonScalar.ReadDateOnly,
            static value => value.ToDateOnly(),
            WriteDateOnly),
        new SeriesJsonCodec<DateTime>(
            SeriesJsonScalar.ReadDateTime,
            static value => value.ToDateTime(),
            static (writer, value) => writer.WriteStringValue(value)),
        new SeriesJsonCodec<DateTimeOffset>(
            SeriesJsonScalar.ReadDateTimeOffset,
            static value => value.ToDateTimeOffset(),
            static (writer, value) => writer.WriteStringValue(value)),
        new SeriesJsonCodec<bool>(
            SeriesJsonScalar.ReadBoolean,
            static value => value.ToBoolean(),
            static (writer, value) => writer.WriteBooleanValue(value)),
        new SeriesJsonCodec<char>(
            SeriesJsonScalar.ReadChar,
            static value => value.ToChar(),
            static (writer, value) => writer.WriteCharValue(value)),
        new SeriesJsonCodec<string>(
            SeriesJsonScalar.ReadString,
            static value => value.Text ?? throw JsonExceptionHelper.NullString(),
            static (writer, value) => writer.WriteTextValue(value)),
        NaNumber<NaFloat<double>, double>(static value => value.ToNaFloat64()),
        NaNumber<NaFloat<float>, float>(static value => value.ToNaFloat32()),
        NaNumber<NaFloat<Half>, Half>(static value => value.ToNaFloat16()),
        NaNumber<NaInt<long>, long>(static value => value.ToNaInt64()),
        NaNumber<NaInt<ulong>, ulong>(static value => value.ToNaUInt64()),
        NaNumber<NaInt<int>, int>(static value => value.ToNaInt32()),
        NaNumber<NaInt<uint>, uint>(static value => value.ToNaUInt32()),
        NaNumber<NaInt<short>, short>(static value => value.ToNaInt16()),
        NaNumber<NaInt<ushort>, ushort>(static value => value.ToNaUInt16()),
        NaNumber<NaInt<sbyte>, sbyte>(static value => value.ToNaInt8()),
        NaNumber<NaInt<byte>, byte>(static value => value.ToNaUInt8()),
        NaNumber<NaInt<DateTime64>, DateTime64>(static value => value.ToNaDateTime64()),
        new SeriesJsonCodec<NaValue<decimal>>(
            SeriesJsonScalar.ReadNaDecimal,
            static value => value.ToNaDecimal(),
            static (writer, value) => writer.WriteNullableNumberValue<NaValue<decimal>, decimal>(value)),
        new SeriesJsonCodec<NaValue<DateOnly>>(
            SeriesJsonScalar.ReadNaDateOnly,
            static value => value.ToNaDateOnly(),
            static (writer, value) => WriteNaValue(writer, value, WriteDateOnly)),
        new SeriesJsonCodec<NaValue<DateTime>>(
            SeriesJsonScalar.ReadNaDateTime,
            static value => value.ToNaDateTime(),
            static (writer, value) => WriteNaValue(writer, value, static (writer, value) => writer.WriteStringValue(value))),
        new SeriesJsonCodec<NaValue<DateTimeOffset>>(
            SeriesJsonScalar.ReadNaDateTimeOffset,
            static value => value.ToNaDateTimeOffset(),
            static (writer, value) => WriteNaValue(writer, value, static (writer, value) => writer.WriteStringValue(value))),
        new SeriesJsonCodec<NaValue<bool>>(
            SeriesJsonScalar.ReadNaBoolean,
            static value => value.ToNaBoolean(),
            static (writer, value) => WriteNaValue(writer, value, static (writer, value) => writer.WriteBooleanValue(value))),
        new SeriesJsonCodec<NaValue<char>>(
            SeriesJsonScalar.ReadNaChar,
            static value => value.ToNaChar(),
            static (writer, value) => WriteNaValue(writer, value, static (writer, value) => writer.WriteCharValue(value))),
        new SeriesJsonCodec<NaValue<string>>(
            SeriesJsonScalar.ReadNaString,
            static value => value.ToNaString(),
            static (writer, value) => WriteNaValue(writer, value, static (writer, value) => writer.WriteTextValue(value))),
    }.ToFrozenDictionary(static codec => codec.DataType);

    protected abstract SeriesDataType DataType { get; }

    /// <summary>Gets a codec for each element type that JSON supports.</summary>
    public static ImmutableArray<SeriesJsonCodec> All => s_codecs.Values;

    /// <summary>Gets the codec for <paramref name="dataType"/>.</summary>
    /// <exception cref="JsonException">JSON does not support the type.</exception>
    public static SeriesJsonCodec Get(SeriesDataType dataType)
    {
        return TryGet(dataType, out var codec)
            ? codec
            : throw new JsonException($"Unsupported data type: {dataType}");
    }

    /// <summary>Gets the codec for <paramref name="dataType"/>, if JSON supports the type.</summary>
    public static bool TryGet(SeriesDataType dataType, [NotNullWhen(true)] out SeriesJsonCodec? codec)
    {
        return s_codecs.TryGetValue(dataType, out codec);
    }

    /// <summary>Gets the codec for the type that the tag <paramref name="label"/> names.</summary>
    /// <exception cref="JsonException">The tag is not known, or JSON does not support its type.</exception>
    public static SeriesJsonCodec Get(string label)
    {
        return Series.TryGetDataType(label, out var dataType)
            ? Get(dataType)
            : throw new JsonException($"Unsupported data type: {label}");
    }

    public abstract SeriesValue ReadValue(ref Utf8JsonReader reader);

    public abstract void WriteValue(Utf8JsonWriter writer, SeriesValue value);

    /// <summary>Writes <paramref name="series"/> if this codec is for its element type.</summary>
    public abstract bool TryWriteValues(Utf8JsonWriter writer, IReadOnlySeries series, JsonSerializerOptions options);

    /// <summary>Writes <paramref name="categorySet"/> if this codec is for its element type.</summary>
    public abstract bool TryWriteCategorySet(
        Utf8JsonWriter writer, IReadOnlyCategorySet categorySet, JsonSerializerOptions options);

    /// <summary>Writes <paramref name="labels"/> if this codec is for their value type.</summary>
    public abstract bool TryWriteLabels(
        Utf8JsonWriter writer, IReadOnlyValueLabelCollection labels, JsonSerializerOptions options);

    public abstract Series ReadValues(ref Utf8JsonReader reader, int length, SeriesJsonFormat format);

    public abstract ICategorySet CreateCategorySet(Series values, bool ordered);

    public abstract ValueLabelCollection ReadLabels(ref Utf8JsonReader reader, int length);

    public abstract ValueLabelCollection CreateEmptyLabels();

    public abstract Series CreateSeries(Series data, string? name, ICategorySet? categories, ValueLabelCollection? labels);

    private static SeriesJsonCodec<T> Number<T>(Func<SeriesValue, T> getValue)
        where T : struct, INumber<T>
    {
        return new(
            SeriesJsonScalar.ReadNumber<T>, getValue, static (writer, value) => writer.WriteNumberValue(value, true));
    }

    private static SeriesJsonCodec<TSelf> NaNumber<TSelf, T>(Func<SeriesValue, TSelf> getValue)
        where T : struct, INumber<T>, IMinMaxValue<T>
        where TSelf : struct, INaNumber<TSelf, T>
    {
        return new(
            SeriesJsonScalar.ReadNaNumber<TSelf, T>,
            getValue,
            static (writer, value) => writer.WriteNullableNumberValue<TSelf, T>(value, true),
            SeriesJsonScalar.ReadNaNumberLabel<TSelf, T>);
    }

    private static void WriteDateOnly(Utf8JsonWriter writer, DateOnly value)
    {
        Span<byte> date = stackalloc byte[10];
        if (!value.TryFormat(date, out int written, "O", CultureInfo.InvariantCulture))
        {
            throw new JsonException("Could not format a date as yyyy-MM-dd.");
        }

        writer.WriteStringValue(date[..written]);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteNaValue<T>(Utf8JsonWriter writer, NaValue<T> value, JsonValueWriter<T> writeValue)
        where T : IEquatable<T>, IComparable<T>, ISpanParsable<T>
    {
        if (value.HasValue)
        {
            writeValue(writer, value.Value);
        }
        else
        {
            writer.WriteNullValue();
        }
    }
}

/// <summary>Finds the codec for an element type that is known at compile time.</summary>
/// <remarks>
/// The codec class cannot hold this field: it could be set while the table is still being built, and so stay null.
/// </remarks>
internal static class SeriesJsonCodecOf<T>
    where T : IEquatable<T>
{
    private static readonly SeriesJsonCodec<T>? s_codec = SeriesJsonCodec.All.OfType<SeriesJsonCodec<T>>().FirstOrDefault();

    /// <summary>Gets the codec. The exception message calls the type a <paramref name="role"/> type.</summary>
    /// <exception cref="JsonException">JSON does not support the type.</exception>
    /// <exception cref="NotSupportedException">The type is a 128-bit integer.</exception>
    public static SeriesJsonCodec<T> Get(string role)
    {
        return s_codec ?? throw CreateException(role);
    }

    private static Exception CreateException(string role)
    {
        return typeof(T) == typeof(Int128) || typeof(T) == typeof(UInt128)
            || typeof(T) == typeof(NaInt<Int128>) || typeof(T) == typeof(NaInt<UInt128>)
            ? JsonExceptionHelper.WideIntegerNotSupported()
            : new JsonException($"Unsupported {role} type: {typeof(T)}");
    }
}

/// <param name="readValue">Reads an element or a category.</param>
/// <param name="getValue">Gets the element that a <see cref="SeriesValue"/> of this type holds.</param>
/// <param name="writeValue">Writes an element, a category or a labeled value.</param>
/// <param name="readLabelValue">Reads a labeled value, when its errors differ from those of an element.</param>
internal sealed class SeriesJsonCodec<T>(
    JsonValueReader<T> readValue,
    Func<SeriesValue, T> getValue,
    JsonValueWriter<T> writeValue,
    JsonValueReader<T>? readLabelValue = null)
    : SeriesJsonCodec
    where T : IEquatable<T>
{
    protected override SeriesDataType DataType => Series.GetDataType<T>();

    public override SeriesValue ReadValue(ref Utf8JsonReader reader)
    {
        return SeriesValue.FromValue(readValue(ref reader));
    }

    public override void WriteValue(Utf8JsonWriter writer, SeriesValue value)
    {
        writeValue(writer, getValue(value));
    }

    public void WriteValue(Utf8JsonWriter writer, T value)
    {
        writeValue(writer, value);
    }

    public void WriteValues(Utf8JsonWriter writer, ReadOnlySpan<T> values)
    {
        foreach (var value in values)
        {
            writeValue(writer, value);
        }
    }

    public override bool TryWriteValues(Utf8JsonWriter writer, IReadOnlySeries series, JsonSerializerOptions options)
    {
        if (series is not IReadOnlySeries<T> typed)
        {
            return false;
        }

        SeriesValuesJsonWriter.WriteValues(writer, typed, options);
        return true;
    }

    public override bool TryWriteCategorySet(
        Utf8JsonWriter writer, IReadOnlyCategorySet categorySet, JsonSerializerOptions options)
    {
        if (categorySet is not IReadOnlyCategorySet<T> typed)
        {
            return false;
        }

        CategorySetJsonWriter.WriteCategorySet(writer, typed, options);
        return true;
    }

    public override bool TryWriteLabels(
        Utf8JsonWriter writer, IReadOnlyValueLabelCollection labels, JsonSerializerOptions options)
    {
        if (labels is not IReadOnlyValueLabelCollection<T> typed)
        {
            return false;
        }

        ValueLabelCollectionJsonWriter.WriteCollection(writer, typed, options);
        return true;
    }

    public override Series ReadValues(ref Utf8JsonReader reader, int length, SeriesJsonFormat format)
    {
        return SeriesValuesJsonReader.ReadValues(ref reader, length, format, readValue);
    }

    public override ICategorySet CreateCategorySet(Series values, bool ordered)
    {
        // Reserve only for the values actually read, never for an unverified length.
        var set = new CategorySet<T>(values.Length, ordered);

        foreach (var value in ((Series<T>)values).AsReadOnlySpan())
        {
            if (ordered && MissingValue<T>.Is(value))
            {
                throw new JsonException("An ordered category set cannot list a missing value.");
            }

            if (!set.Add(value))
            {
                throw new JsonException("Category set values must be unique.");
            }
        }

        return set;
    }

    public override ValueLabelCollection ReadLabels(ref Utf8JsonReader reader, int length)
    {
        return ValueLabelCollectionJsonReader.ReadLabels(ref reader, length, readLabelValue ?? readValue);
    }

    public override ValueLabelCollection CreateEmptyLabels()
    {
        return new ValueLabelCollection<T>();
    }

    public override Series CreateSeries(Series data, string? name, ICategorySet? categories, ValueLabelCollection? labels)
    {
        if (categories is not null and not CategorySet<T>)
        {
            throw new JsonException($"Category set type '{categories.GetType()}' does not match series data type '{typeof(T)}'.");
        }

        if (labels is not null and not ValueLabelCollection<T>)
        {
            throw new JsonException($"Value label collection type '{labels.GetType()}' does not match series data type '{typeof(T)}'.");
        }

        try
        {
            return new Series<T>(
                ((Series<T>)data).AsMemory(), name, (CategorySet<T>?)categories, (ValueLabelCollection<T>?)labels);
        }
        catch (ArgumentException ex)
        {
            throw new JsonException("Failed to create series from deserialized components.", ex);
        }
    }
}
