// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// Writes the values of a series to JSON.
/// </summary>
public static class SeriesValuesJsonWriter
{
    /// <summary>
    /// Writes the values of a series to JSON.
    /// </summary>
    /// <param name="writer">The <see cref="Utf8JsonWriter"/> used to write the JSON.</param>
    /// <param name="series">The series to serialize.</param>
    /// <param name="options">The serializer options used for the elements.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>,
    /// <paramref name="series"/> is <see langword="null"/>, or
    /// <paramref name="options"/> is <see langword="null"/>.</exception>
    public static void WriteValues(Utf8JsonWriter writer, IReadOnlySeries series, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(series);
        JsonExceptionHelper.ThrowIfWideInteger(series.DataType);
        ArgumentNullException.ThrowIfNull(options);

        if (series.IsNullable)
        {
            WriteNaValues(writer, series, options);
            return;
        }

        // switches over non-NA series types

        switch (series)
        {
            case IReadOnlySeries<int> intSeries:
                WriteValues(writer, intSeries, options);
                return;
            case IReadOnlySeries<long> longSeries:
                WriteValues(writer, longSeries, options);
                return;
            case IReadOnlySeries<float> floatSeries:
                WriteValues(writer, floatSeries, options);
                return;
            case IReadOnlySeries<double> doubleSeries:
                WriteValues(writer, doubleSeries, options);
                return;
            case IReadOnlySeries<decimal> decimalSeries:
                WriteValues(writer, decimalSeries, options);
                return;
            case IReadOnlySeries<Half> halfSeries:
                WriteValues(writer, halfSeries, options);
                return;
            case IReadOnlySeries<uint> uintSeries:
                WriteValues(writer, uintSeries, options);
                return;
            case IReadOnlySeries<ulong> ulongSeries:
                WriteValues(writer, ulongSeries, options);
                return;
            case IReadOnlySeries<DateTime64> dateTime64Series:
                WriteValues(writer, dateTime64Series, options);
                return;
            case IReadOnlySeries<short> shortSeries:
                WriteValues(writer, shortSeries, options);
                return;
            case IReadOnlySeries<ushort> ushortSeries:
                WriteValues(writer, ushortSeries, options);
                return;
            case IReadOnlySeries<sbyte> sbyteSeries:
                WriteValues(writer, sbyteSeries, options);
                return;
            case IReadOnlySeries<byte> byteSeries:
                WriteValues(writer, byteSeries, options);
                return;
            case IReadOnlySeries<string> stringSeries:
                WriteValues(writer, stringSeries, options);
                return;
            case IReadOnlySeries<char> charSeries:
                WriteValues(writer, charSeries, options);
                return;
            case IReadOnlySeries<bool> boolSeries:
                WriteValues(writer, boolSeries, options);
                return;
            case IReadOnlySeries<DateTimeOffset> dateTimeOffsetSeries:
                WriteValues(writer, dateTimeOffsetSeries, options);
                return;
            case IReadOnlySeries<DateTime> dateTimeSeries:
                WriteValues(writer, dateTimeSeries, options);
                return;
            default:
                throw new JsonException("Unsupported series type");
        }
    }

    // switches over NA series types
    private static void WriteNaValues(Utf8JsonWriter writer, IReadOnlySeries series, JsonSerializerOptions options)
    {
        Debug.Assert(series.IsNullable);

        switch (series)
        {
            case IReadOnlySeries<NaInt<int>> intSeries:
                WriteValues(writer, intSeries, options);
                return;
            case IReadOnlySeries<NaInt<long>> longSeries:
                WriteValues(writer, longSeries, options);
                return;
            case IReadOnlySeries<NaFloat<float>> floatSeries:
                WriteValues(writer, floatSeries, options);
                return;
            case IReadOnlySeries<NaFloat<double>> doubleSeries:
                WriteValues(writer, doubleSeries, options);
                return;
            case IReadOnlySeries<NaFloat<Half>> halfSeries:
                WriteValues(writer, halfSeries, options);
                return;
            case IReadOnlySeries<NaInt<uint>> uintSeries:
                WriteValues(writer, uintSeries, options);
                return;
            case IReadOnlySeries<NaInt<ulong>> ulongSeries:
                WriteValues(writer, ulongSeries, options);
                return;
            case IReadOnlySeries<NaInt<DateTime64>> dateTime64Series:
                WriteValues(writer, dateTime64Series, options);
                return;
            case IReadOnlySeries<NaInt<short>> shortSeries:
                WriteValues(writer, shortSeries, options);
                return;
            case IReadOnlySeries<NaInt<ushort>> ushortSeries:
                WriteValues(writer, ushortSeries, options);
                return;
            case IReadOnlySeries<NaInt<sbyte>> sbyteSeries:
                WriteValues(writer, sbyteSeries, options);
                return;
            case IReadOnlySeries<NaInt<byte>> byteSeries:
                WriteValues(writer, byteSeries, options);
                return;
            case IReadOnlySeries<NaValue<string>> stringSeries:
                WriteValues(writer, stringSeries, options);
                return;
            case IReadOnlySeries<NaValue<char>> charSeries:
                WriteValues(writer, charSeries, options);
                return;
            case IReadOnlySeries<NaValue<bool>> boolSeries:
                WriteValues(writer, boolSeries, options);
                return;
            case IReadOnlySeries<NaValue<DateTimeOffset>> dateTimeOffsetSeries:
                WriteValues(writer, dateTimeOffsetSeries, options);
                return;
            case IReadOnlySeries<NaValue<DateTime>> dateTimeSeries:
                WriteValues(writer, dateTimeSeries, options);
                return;
            default:
                throw new JsonException("Unsupported series type");
        }
    }

    /// <summary>Writes the values of a strongly-typed <see cref="IReadOnlySeries{T}"/> to <paramref name="writer"/>.</summary>
    public static void WriteValues<T>(Utf8JsonWriter writer, IReadOnlySeries<T> series, JsonSerializerOptions options)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(series);
        JsonExceptionHelper.ThrowIfWideInteger(series.DataType);
        JsonExceptionHelper.ThrowIfLengthExceedsSerializationLimit(series.Length);

        if (series.IsNullable)
        {
            WriteNaValues(writer, series);
            return;
        }

        writer.WriteStartObject();

        writer.WriteString(NumericsPropertyNames.DataType, Series.GetDataTypeLabel(series.DataType));

        writer.WriteNumber(NumericsPropertyNames.Length, series.Length);

        writer.WritePropertyName(NumericsPropertyNames.Values);

        if (series.Length == 0)
        {
            writer.WriteStartArray();
            writer.WriteEndArray();
            writer.WriteEndObject();
            return;
        }

        if (series.IsNumeric)
        {
            WriteNumberArray(writer, series);
        }
        else if (series is IReadOnlySeries<string> stringSeries)
        {
            WriteStringArray(writer, stringSeries.AsReadOnlySpan());
        }
        else if (series is IReadOnlySeries<char> charSeries)
        {
            WriteCharArray(writer, charSeries.AsReadOnlySpan());
        }
        else if (series is IReadOnlySeries<DateTime> dateTimeSeries)
        {
            WriteDateTimeArray(writer, dateTimeSeries.AsReadOnlySpan());
        }
        else if (series is IReadOnlySeries<DateTimeOffset> dateTimeOffsetSeries)
        {
            WriteDateTimeOffsetArray(writer, dateTimeOffsetSeries.AsReadOnlySpan());
        }
        else if (series is IReadOnlySeries<bool> boolSeries)
        {
            WriteBooleanArray(writer, boolSeries.AsReadOnlySpan());
        }
        else
        {
            throw new JsonException($"Unsupported series type: {typeof(T)}");
        }

        writer.WriteEndObject();
    }

    private static void WriteNaValues<T>(
        Utf8JsonWriter writer,
        IReadOnlySeries<T> series)
        where T : IEquatable<T>
    {
        Debug.Assert(writer is not null);
        Debug.Assert(series is not null);
        Debug.Assert(series.Length <= SeriesJsonConstants.MaximumSerializedLength);

        writer.WriteStartObject();

        writer.WriteString(NumericsPropertyNames.DataType, Series.GetDataTypeLabel(series.DataType));

        writer.WriteNumber(NumericsPropertyNames.Length, series.Length);

        writer.WritePropertyName(NumericsPropertyNames.Values);

        if (series.Length == 0)
        {
            writer.WriteStartArray();
            writer.WriteEndArray();
            writer.WriteEndObject();
            return;
        }

        if (series.IsNumeric)
        {
            WriteNaNumberArray(writer, series);
        }
        else if (series is IReadOnlySeries<NaValue<string>> stringSeries)
        {
            WriteNaStringArray(writer, stringSeries.AsReadOnlySpan());
        }
        else if (series is IReadOnlySeries<NaValue<char>> charSeries)
        {
            WriteNaCharArray(writer, charSeries.AsReadOnlySpan());
        }
        else if (series is IReadOnlySeries<NaValue<DateTime>> dateTimeSeries)
        {
            WriteNaDateTimeArray(writer, dateTimeSeries.AsReadOnlySpan());
        }
        else if (series is IReadOnlySeries<NaValue<DateTimeOffset>> dateTimeOffsetSeries)
        {
            WriteNaDateTimeOffsetArray(writer, dateTimeOffsetSeries.AsReadOnlySpan());
        }
        else if (series is IReadOnlySeries<NaValue<bool>> boolSeries)
        {
            WriteNaBooleanArray(writer, boolSeries.AsReadOnlySpan());
        }
        else
        {
            throw new JsonException($"Unsupported series type: {typeof(T)}");
        }

        writer.WriteEndObject();
    }

    /// <summary>
    /// Writes a series value to JSON.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="JsonException">JSON does not support <typeparamref name="T"/>, or the value has a lone surrogate character.</exception>
    /// <exception cref="NotSupportedException"><paramref name="value"/> is a 128-bit integer.</exception>
    public static void WriteValue<T>(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);

        switch (value)
        {
            case byte byteValue:
                writer.WriteNumberValue(byteValue);
                return;
            case sbyte sbyteValue:
                writer.WriteNumberValue(sbyteValue);
                return;
            case short shortValue:
                writer.WriteNumberValue(shortValue);
                return;
            case ushort ushortValue:
                writer.WriteNumberValue(ushortValue);
                return;
            case int intValue:
                writer.WriteNumberValue(intValue);
                return;
            case uint uintValue:
                writer.WriteNumberValue(uintValue);
                return;
            case long longValue:
                writer.WriteNumberValue(longValue);
                return;
            case ulong ulongValue:
                writer.WriteNumberValue(ulongValue);
                return;
            case Int128:
                throw JsonExceptionHelper.WideIntegerNotSupported();
            case UInt128:
                throw JsonExceptionHelper.WideIntegerNotSupported();
            case float floatValue:
                writer.WriteNumberValue(floatValue, true);
                return;
            case double doubleValue:
                writer.WriteNumberValue(doubleValue, true);
                return;
            case decimal decimalValue:
                writer.WriteNumberValue(decimalValue);
                return;
            case DateTime64 dateTime64Value:
                writer.WriteNumberValue(dateTime64Value);
                return;
            case Half halfValue:
                writer.WriteNumberValue(halfValue, true);
                return;
            case DateTime dateTimeValue:
                writer.WriteStringValue(dateTimeValue);
                return;
            case DateTimeOffset dateTimeOffsetValue:
                writer.WriteStringValue(dateTimeOffsetValue);
                return;
            case string stringValue:
                writer.WriteTextValue(stringValue);
                return;
            case bool boolValue:
                writer.WriteBooleanValue(boolValue);
                return;
            case char charValue:
                writer.WriteCharValue(charValue);
                return;
            case NaInt<byte> naByteValue:
                writer.WriteNullableNumberValue<NaInt<byte>, byte>(naByteValue);
                return;
            case NaInt<sbyte> naSbyteValue:
                writer.WriteNullableNumberValue<NaInt<sbyte>, sbyte>(naSbyteValue);
                return;
            case NaInt<short> naShortValue:
                writer.WriteNullableNumberValue<NaInt<short>, short>(naShortValue);
                return;
            case NaInt<ushort> ushortValue:
                writer.WriteNullableNumberValue<NaInt<ushort>, ushort>(ushortValue);
                return;
            case NaInt<int> intValue:
                writer.WriteNullableNumberValue<NaInt<int>, int>(intValue);
                return;
            case NaInt<uint> uintValue:
                writer.WriteNullableNumberValue<NaInt<uint>, uint>(uintValue);
                return;
            case NaInt<long> longValue:
                writer.WriteNullableNumberValue<NaInt<long>, long>(longValue);
                return;
            case NaInt<ulong> ulongValue:
                writer.WriteNullableNumberValue<NaInt<ulong>, ulong>(ulongValue);
                return;
            case NaInt<Int128>:
                throw JsonExceptionHelper.WideIntegerNotSupported();
            case NaInt<UInt128>:
                throw JsonExceptionHelper.WideIntegerNotSupported();
            case NaFloat<float> floatValue:
                writer.WriteNullableNumberValue<NaFloat<float>, float>(floatValue, true);
                return;
            case NaFloat<double> doubleValue:
                writer.WriteNullableNumberValue<NaFloat<double>, double>(doubleValue, true);
                return;
            case NaInt<DateTime64> dateTime64Value:
                writer.WriteNullableNumberValue<NaInt<DateTime64>, DateTime64>(dateTime64Value);
                return;
            case NaFloat<Half> halfValue:
                writer.WriteNullableNumberValue<NaFloat<Half>, Half>(halfValue, true);
                return;
            case NaValue<DateTime> dateTimeValue:
                WriteNaValue(writer, dateTimeValue, static (writer, value) => writer.WriteStringValue(value));
                return;
            case NaValue<DateTimeOffset> dateTimeOffsetValue:
                WriteNaValue(writer, dateTimeOffsetValue, static (writer, value) => writer.WriteStringValue(value));
                return;
            case NaValue<string> stringValue:
                WriteNaValue(writer, stringValue, static (writer, value) => writer.WriteTextValue(value));
                return;
            case NaValue<bool> boolValue:
                WriteNaValue(writer, boolValue, static (writer, value) => writer.WriteBooleanValue(value));
                return;
            case NaValue<char> charValue:
                WriteNaValue(writer, charValue, static (writer, value) => writer.WriteCharValue(value));
                return;
            default:
                break;
        }

        throw new JsonException($"Unsupported value type: {typeof(T)}");
    }

    private static void WriteNumberArray<T>(Utf8JsonWriter writer, IReadOnlySeries<T> series)
        where T : IEquatable<T>
    {
        Debug.Assert(writer is not null);
        Debug.Assert(series is not null);
        Debug.Assert(series.Length <= SeriesJsonConstants.MaximumSerializedLength);
        Debug.Assert(!series.IsNullable);

        switch (series)
        {
            case IReadOnlySeries<byte> byteSeries:
                WriteNumberSpan(writer, byteSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<sbyte> sbyteSeries:
                WriteNumberSpan(writer, sbyteSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<short> shortSeries:
                WriteNumberSpan(writer, shortSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<ushort> ushortSeries:
                WriteNumberSpan(writer, ushortSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<int> intSeries:
                WriteNumberSpan(writer, intSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<uint> uintSeries:
                WriteNumberSpan(writer, uintSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<long> longSeries:
                WriteNumberSpan(writer, longSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<ulong> ulongSeries:
                WriteNumberSpan(writer, ulongSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<float> floatSeries:
                WriteNumberSpan(writer, floatSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<double> doubleSeries:
                WriteNumberSpan(writer, doubleSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<decimal> decimalSeries:
                WriteNumberSpan(writer, decimalSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<Half> halfSeries:
                WriteNumberSpan(writer, halfSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<DateTime64> dateTime64Series:
                WriteNumberSpan(writer, dateTime64Series.AsReadOnlySpan());
                break;
            case IReadOnlySeries<Int128>:
                throw JsonExceptionHelper.WideIntegerNotSupported();
            case IReadOnlySeries<UInt128>:
                throw JsonExceptionHelper.WideIntegerNotSupported();
            default:
                throw new JsonException($"Unsupported numeric series type: {typeof(T)}");
        }

        static void WriteNumberSpan<TNumber>(Utf8JsonWriter writer, ReadOnlySpan<TNumber> values)
            where TNumber : struct, INumber<TNumber>
        {
            Debug.Assert(values.Length > 0);
            WriteArray(writer, values, static (writer, value) => writer.WriteNumberValue(value, true));
        }
    }

    private static void WriteNaNumberArray<T>(Utf8JsonWriter writer, IReadOnlySeries<T> series)
        where T : IEquatable<T>
    {
        Debug.Assert(writer is not null);
        Debug.Assert(series is not null);
        Debug.Assert(series.Length <= SeriesJsonConstants.MaximumSerializedLength);
        Debug.Assert(series.IsNullable);

        switch (series)
        {
            case IReadOnlySeries<NaInt<byte>> byteSeries:
                WriteNaNumberSpan<NaInt<byte>, byte>(writer, byteSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<NaInt<sbyte>> sbyteSeries:
                WriteNaNumberSpan<NaInt<sbyte>, sbyte>(writer, sbyteSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<NaInt<short>> shortSeries:
                WriteNaNumberSpan<NaInt<short>, short>(writer, shortSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<NaInt<ushort>> ushortSeries:
                WriteNaNumberSpan<NaInt<ushort>, ushort>(writer, ushortSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<NaInt<int>> intSeries:
                WriteNaNumberSpan<NaInt<int>, int>(writer, intSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<NaInt<uint>> uintSeries:
                WriteNaNumberSpan<NaInt<uint>, uint>(writer, uintSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<NaInt<long>> longSeries:
                WriteNaNumberSpan<NaInt<long>, long>(writer, longSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<NaInt<ulong>> ulongSeries:
                WriteNaNumberSpan<NaInt<ulong>, ulong>(writer, ulongSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<NaFloat<float>> floatSeries:
                WriteNaNumberSpan<NaFloat<float>, float>(writer, floatSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<NaFloat<double>> doubleSeries:
                WriteNaNumberSpan<NaFloat<double>, double>(writer, doubleSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<NaFloat<Half>> halfSeries:
                WriteNaNumberSpan<NaFloat<Half>, Half>(writer, halfSeries.AsReadOnlySpan());
                break;
            case IReadOnlySeries<NaInt<DateTime64>> dateTime64Series:
                WriteNaNumberSpan<NaInt<DateTime64>, DateTime64>(writer, dateTime64Series.AsReadOnlySpan());
                break;
            case IReadOnlySeries<NaInt<Int128>>:
                throw JsonExceptionHelper.WideIntegerNotSupported();
            case IReadOnlySeries<NaInt<UInt128>>:
                throw JsonExceptionHelper.WideIntegerNotSupported();
            default:
                throw new JsonException($"Unsupported numeric series type: {typeof(T)}");
        }

        static void WriteNaNumberSpan<TSelf, TNum>(Utf8JsonWriter writer, ReadOnlySpan<TSelf> values)
            where TNum : struct, INumber<TNum>
            where TSelf : struct, INaValue<TSelf, TNum>
        {
            Debug.Assert(values.Length > 0);
            WriteArray(writer, values, static (writer, value) => writer.WriteNullableNumberValue<TSelf, TNum>(value, true));
        }
    }

    private static void WriteCharArray(Utf8JsonWriter writer, ReadOnlySpan<char> values)
    {
        WriteArray(writer, values, static (writer, value) => writer.WriteCharValue(value));
    }

    private static void WriteNaCharArray(Utf8JsonWriter writer, ReadOnlySpan<NaValue<char>> values)
    {
        WriteArray(writer, values, static (writer, value) =>
            WriteNaValue(writer, value, static (writer, value) => writer.WriteCharValue(value)));
    }

    private static void WriteStringArray(Utf8JsonWriter writer, ReadOnlySpan<string?> values)
    {
        WriteArray(writer, values, static (writer, value) => writer.WriteTextValue(value));
    }

    private static void WriteNaStringArray(Utf8JsonWriter writer, ReadOnlySpan<NaValue<string>> values)
    {
        WriteArray(writer, values, static (writer, value) =>
            WriteNaValue(writer, value, static (writer, value) => writer.WriteTextValue(value)));
    }

    private static void WriteBooleanArray(Utf8JsonWriter writer, ReadOnlySpan<bool> values)
    {
        WriteArray(writer, values, static (writer, value) => writer.WriteBooleanValue(value));
    }

    private static void WriteNaBooleanArray(Utf8JsonWriter writer, ReadOnlySpan<NaValue<bool>> values)
    {
        WriteArray(writer, values, static (writer, value) =>
            WriteNaValue(writer, value, static (writer, value) => writer.WriteBooleanValue(value)));
    }

    private static void WriteDateTimeArray(Utf8JsonWriter writer, ReadOnlySpan<DateTime> values)
    {
        WriteArray(writer, values, static (writer, value) => writer.WriteStringValue(value));
    }

    private static void WriteNaDateTimeArray(Utf8JsonWriter writer, ReadOnlySpan<NaValue<DateTime>> values)
    {
        WriteArray(writer, values, static (writer, value) =>
            WriteNaValue(writer, value, static (writer, value) => writer.WriteStringValue(value)));
    }

    private static void WriteDateTimeOffsetArray(Utf8JsonWriter writer, ReadOnlySpan<DateTimeOffset> values)
    {
        WriteArray(writer, values, static (writer, value) => writer.WriteStringValue(value));
    }

    private static void WriteNaDateTimeOffsetArray(Utf8JsonWriter writer, ReadOnlySpan<NaValue<DateTimeOffset>> values)
    {
        WriteArray(writer, values, static (writer, value) =>
            WriteNaValue(writer, value, static (writer, value) => writer.WriteStringValue(value)));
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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteArray<T>(
        Utf8JsonWriter writer,
        ReadOnlySpan<T> values,
        JsonValueWriter<T> writeValue)
    {
        writer.WriteStartArray();

        foreach (var value in values)
        {
            writeValue(writer, value);
        }

        writer.WriteEndArray();
    }
}
