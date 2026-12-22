// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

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
        new SeriesJsonCodec<DateTime>(SeriesJsonScalar.ReadDateTime, static value => value.ToDateTime()),
        new SeriesJsonCodec<DateTimeOffset>(SeriesJsonScalar.ReadDateTimeOffset, static value => value.ToDateTimeOffset()),
        new SeriesJsonCodec<bool>(SeriesJsonScalar.ReadBoolean, static value => value.ToBoolean()),
        new SeriesJsonCodec<char>(SeriesJsonScalar.ReadChar, static value => value.ToChar()),
        new SeriesJsonCodec<string>(
            SeriesJsonScalar.ReadString, static value => value.Text ?? throw JsonExceptionHelper.NullString()),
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
        new SeriesJsonCodec<NaValue<DateTime>>(SeriesJsonScalar.ReadNaDateTime, static value => value.ToNaDateTime()),
        new SeriesJsonCodec<NaValue<DateTimeOffset>>(
            SeriesJsonScalar.ReadNaDateTimeOffset, static value => value.ToNaDateTimeOffset()),
        new SeriesJsonCodec<NaValue<bool>>(SeriesJsonScalar.ReadNaBoolean, static value => value.ToNaBoolean()),
        new SeriesJsonCodec<NaValue<char>>(SeriesJsonScalar.ReadNaChar, static value => value.ToNaChar()),
        new SeriesJsonCodec<NaValue<string>>(SeriesJsonScalar.ReadNaString, static value => value.ToNaString()),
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

    public abstract void WriteValue(Utf8JsonWriter writer, SeriesValue value, JsonSerializerOptions options);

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
        return new(SeriesJsonScalar.ReadNumber<T>, getValue);
    }

    private static SeriesJsonCodec<TSelf> NaNumber<TSelf, T>(Func<SeriesValue, TSelf> getValue)
        where T : struct, INumber<T>, IMinMaxValue<T>
        where TSelf : struct, INaNumber<TSelf, T>
    {
        return new(SeriesJsonScalar.ReadNaNumber<TSelf, T>, getValue, SeriesJsonScalar.ReadNaNumberLabel<TSelf, T>);
    }
}

/// <param name="readValue">Reads an element or a category.</param>
/// <param name="getValue">Gets the element that a <see cref="SeriesValue"/> of this type holds.</param>
/// <param name="readLabelValue">Reads a labelled value, when its errors differ from those of an element.</param>
internal sealed class SeriesJsonCodec<T>(
    JsonValueReader<T> readValue,
    Func<SeriesValue, T> getValue,
    JsonValueReader<T>? readLabelValue = null)
    : SeriesJsonCodec
    where T : IEquatable<T>
{
    protected override SeriesDataType DataType => Series.GetDataType<T>();

    public override SeriesValue ReadValue(ref Utf8JsonReader reader)
    {
        return SeriesValue.FromValue(readValue(ref reader));
    }

    public override void WriteValue(Utf8JsonWriter writer, SeriesValue value, JsonSerializerOptions options)
    {
        SeriesValuesJsonWriter.WriteValue(writer, getValue(value), options);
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
