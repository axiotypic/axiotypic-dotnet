// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// JSON serialization helpers for <see cref="IReadOnlyCategorySet"/>. The
/// type-erased entry point dispatches to the appropriate strongly-typed
/// writer by element type.
/// </summary>
public static class CategorySetJsonWriter
{
    /// <summary>Writes <paramref name="categorySet"/> to <paramref name="writer"/> using a type-aware dispatch.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="categorySet"/> is <see langword="null"/>.</exception>
    public static void WriteCategorySet(
        Utf8JsonWriter writer,
        IReadOnlyCategorySet categorySet,
        JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(categorySet);

        switch (categorySet)
        {
            case IReadOnlyCategorySet<int> intCategorySet:
                WriteCategorySet(writer, intCategorySet, options);
                return;
            case IReadOnlyCategorySet<long> longCategorySet:
                WriteCategorySet(writer, longCategorySet, options);
                return;
            case IReadOnlyCategorySet<float> floatCategorySet:
                WriteCategorySet(writer, floatCategorySet, options);
                return;
            case IReadOnlyCategorySet<double> doubleCategorySet:
                WriteCategorySet(writer, doubleCategorySet, options);
                return;
            case IReadOnlyCategorySet<decimal> decimalCategorySet:
                WriteCategorySet(writer, decimalCategorySet, options);
                return;
            case IReadOnlyCategorySet<Half> halfCategorySet:
                WriteCategorySet(writer, halfCategorySet, options);
                return;
            case IReadOnlyCategorySet<uint> uintCategorySet:
                WriteCategorySet(writer, uintCategorySet, options);
                return;
            case IReadOnlyCategorySet<ulong> ulongCategorySet:
                WriteCategorySet(writer, ulongCategorySet, options);
                return;
            case IReadOnlyCategorySet<DateTime64> dateTime64CategorySet:
                WriteCategorySet(writer, dateTime64CategorySet, options);
                return;
            case IReadOnlyCategorySet<short> shortCategorySet:
                WriteCategorySet(writer, shortCategorySet, options);
                return;
            case IReadOnlyCategorySet<ushort> ushortCategorySet:
                WriteCategorySet(writer, ushortCategorySet, options);
                return;
            case IReadOnlyCategorySet<sbyte> sbyteCategorySet:
                WriteCategorySet(writer, sbyteCategorySet, options);
                return;
            case IReadOnlyCategorySet<byte> byteCategorySet:
                WriteCategorySet(writer, byteCategorySet, options);
                return;
            case IReadOnlyCategorySet<Int128>:
                throw JsonExceptionHelper.WideIntegerNotSupported();
            case IReadOnlyCategorySet<UInt128>:
                throw JsonExceptionHelper.WideIntegerNotSupported();
            case IReadOnlyCategorySet<string> stringCategorySet:
                WriteCategorySet(writer, stringCategorySet, options);
                return;
            case IReadOnlyCategorySet<char> charCategorySet:
                WriteCategorySet(writer, charCategorySet, options);
                return;
            case IReadOnlyCategorySet<bool> boolCategorySet:
                WriteCategorySet(writer, boolCategorySet, options);
                return;
            case IReadOnlyCategorySet<DateTime> dateTimeCategorySet:
                WriteCategorySet(writer, dateTimeCategorySet, options);
                return;
            case IReadOnlyCategorySet<DateTimeOffset> dateTimeOffsetCategorySet:
                WriteCategorySet(writer, dateTimeOffsetCategorySet, options);
                return;
            case IReadOnlyCategorySet<NaInt<int>> naIntCategorySet:
                WriteCategorySet(writer, naIntCategorySet, options);
                return;
            case IReadOnlyCategorySet<NaInt<long>> naLongCategorySet:
                WriteCategorySet(writer, naLongCategorySet, options);
                return;
            case IReadOnlyCategorySet<NaFloat<float>> naFloatCategorySet:
                WriteCategorySet(writer, naFloatCategorySet, options);
                return;
            case IReadOnlyCategorySet<NaFloat<double>> naDoubleCategorySet:
                WriteCategorySet(writer, naDoubleCategorySet, options);
                return;
            case IReadOnlyCategorySet<NaFloat<Half>> naHalfCategorySet:
                WriteCategorySet(writer, naHalfCategorySet, options);
                return;
            case IReadOnlyCategorySet<NaInt<uint>> naUIntCategorySet:
                WriteCategorySet(writer, naUIntCategorySet, options);
                return;
            case IReadOnlyCategorySet<NaInt<ulong>> naULongCategorySet:
                WriteCategorySet(writer, naULongCategorySet, options);
                return;
            case IReadOnlyCategorySet<NaInt<DateTime64>> naDateTime64CategorySet:
                WriteCategorySet(writer, naDateTime64CategorySet, options);
                return;
            case IReadOnlyCategorySet<NaInt<short>> naShortCategorySet:
                WriteCategorySet(writer, naShortCategorySet, options);
                return;
            case IReadOnlyCategorySet<NaInt<ushort>> naUShortCategorySet:
                WriteCategorySet(writer, naUShortCategorySet, options);
                return;
            case IReadOnlyCategorySet<NaInt<sbyte>> naSByteCategorySet:
                WriteCategorySet(writer, naSByteCategorySet, options);
                return;
            case IReadOnlyCategorySet<NaInt<byte>> naByteCategorySet:
                WriteCategorySet(writer, naByteCategorySet, options);
                return;
            case IReadOnlyCategorySet<NaInt<Int128>>:
                throw JsonExceptionHelper.WideIntegerNotSupported();
            case IReadOnlyCategorySet<NaInt<UInt128>>:
                throw JsonExceptionHelper.WideIntegerNotSupported();
            case IReadOnlyCategorySet<NaValue<string>> naStringCategorySet:
                WriteCategorySet(writer, naStringCategorySet, options);
                return;
            case IReadOnlyCategorySet<NaValue<char>> naCharCategorySet:
                WriteCategorySet(writer, naCharCategorySet, options);
                return;
            case IReadOnlyCategorySet<NaValue<bool>> naBoolCategorySet:
                WriteCategorySet(writer, naBoolCategorySet, options);
                return;
            case IReadOnlyCategorySet<NaValue<DateTime>> naDateTimeCategorySet:
                WriteCategorySet(writer, naDateTimeCategorySet, options);
                return;
            case IReadOnlyCategorySet<NaValue<DateTimeOffset>> naDateTimeOffsetCategorySet:
                WriteCategorySet(writer, naDateTimeOffsetCategorySet, options);
                return;
            default:
                throw new JsonException("Unsupported series type");
        }
    }

    /// <summary>Writes a strongly-typed category set of <typeparamref name="T"/> to <paramref name="writer"/>.</summary>
    public static void WriteCategorySet<T>(Utf8JsonWriter writer, IReadOnlyCategorySet<T> categorySet, JsonSerializerOptions options)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(categorySet);

        var dataType = Series.GetDataType<T>();

        // Before anything is written: an empty set has no value for the element writer to refuse.
        JsonExceptionHelper.ThrowIfWideInteger(dataType);
        JsonExceptionHelper.ThrowIfLengthExceedsSerializationLimit(categorySet.Count);

        writer.WriteStartObject();

        writer.WriteString(
            NumericsPropertyNames.DataType,
            Series.GetDataTypeLabel(dataType));

        writer.WriteNumber(NumericsPropertyNames.Length, categorySet.Count);

        // Written only for an ordered set, so the payload of an unordered set is unchanged. It comes
        // before the values so that a reader knows what their order means when it reaches them.
        if (categorySet.IsOrdered)
        {
            writer.WriteBoolean(NumericsPropertyNames.Ordered, true);
        }

        writer.WritePropertyName(NumericsPropertyNames.Values);

        writer.WriteStartArray();

        foreach (var value in categorySet)
        {
            SeriesValuesJsonWriter.WriteValue(writer, value ?? throw JsonExceptionHelper.NullString(), options);
        }

        writer.WriteEndArray();

        writer.WriteEndObject();
    }
}
