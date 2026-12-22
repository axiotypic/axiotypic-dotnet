// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

internal static class ValueLabelCollectionJsonWriter
{
    public static void WriteCollection(
        Utf8JsonWriter writer,
        IReadOnlyValueLabelCollection labels,
        JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(labels);

        switch (labels)
        {
            case IReadOnlyValueLabelCollection<int> intValueLabel:
                WriteCollection(writer, intValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<long> longValueLabel:
                WriteCollection(writer, longValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<float> floatValueLabel:
                WriteCollection(writer, floatValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<double> doubleValueLabel:
                WriteCollection(writer, doubleValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<decimal> decimalValueLabel:
                WriteCollection(writer, decimalValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<Half> halfValueLabel:
                WriteCollection(writer, halfValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<uint> uintValueLabel:
                WriteCollection(writer, uintValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<ulong> ulongValueLabel:
                WriteCollection(writer, ulongValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<DateTime64> dateTime64ValueLabel:
                WriteCollection(writer, dateTime64ValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<short> shortValueLabel:
                WriteCollection(writer, shortValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<ushort> ushortValueLabel:
                WriteCollection(writer, ushortValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<sbyte> sbyteValueLabel:
                WriteCollection(writer, sbyteValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<byte> byteValueLabel:
                WriteCollection(writer, byteValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<Int128>:
                throw JsonExceptionHelper.WideIntegerNotSupported();
            case IReadOnlyValueLabelCollection<UInt128>:
                throw JsonExceptionHelper.WideIntegerNotSupported();
            case IReadOnlyValueLabelCollection<string> stringValueLabel:
                WriteCollection(writer, stringValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<char> charValueLabel:
                WriteCollection(writer, charValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<bool> boolValueLabel:
                WriteCollection(writer, boolValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<DateTime> dateTimeValueLabel:
                WriteCollection(writer, dateTimeValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<DateTimeOffset> dateTimeOffsetValueLabel:
                WriteCollection(writer, dateTimeOffsetValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<NaInt<int>> naIntValueLabel:
                WriteCollection(writer, naIntValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<NaInt<long>> naLongValueLabel:
                WriteCollection(writer, naLongValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<NaFloat<float>> naFloatValueLabel:
                WriteCollection(writer, naFloatValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<NaFloat<double>> naDoubleValueLabel:
                WriteCollection(writer, naDoubleValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<NaFloat<Half>> naHalfValueLabel:
                WriteCollection(writer, naHalfValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<NaInt<uint>> naUIntValueLabel:
                WriteCollection(writer, naUIntValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<NaInt<ulong>> naULongValueLabel:
                WriteCollection(writer, naULongValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<NaInt<DateTime64>> naDateTime64ValueLabel:
                WriteCollection(writer, naDateTime64ValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<NaInt<short>> naShortValueLabel:
                WriteCollection(writer, naShortValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<NaInt<ushort>> naUShortValueLabel:
                WriteCollection(writer, naUShortValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<NaInt<sbyte>> naSByteValueLabel:
                WriteCollection(writer, naSByteValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<NaInt<byte>> naByteValueLabel:
                WriteCollection(writer, naByteValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<NaInt<Int128>>:
                throw JsonExceptionHelper.WideIntegerNotSupported();
            case IReadOnlyValueLabelCollection<NaInt<UInt128>>:
                throw JsonExceptionHelper.WideIntegerNotSupported();
            case IReadOnlyValueLabelCollection<NaValue<string>> naStringValueLabel:
                WriteCollection(writer, naStringValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<NaValue<char>> naCharValueLabel:
                WriteCollection(writer, naCharValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<NaValue<bool>> naBoolValueLabel:
                WriteCollection(writer, naBoolValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<NaValue<DateTime>> naDateTimeValueLabel:
                WriteCollection(writer, naDateTimeValueLabel, options);
                return;
            case IReadOnlyValueLabelCollection<NaValue<DateTimeOffset>> naDateTimeOffsetValueLabel:
                WriteCollection(writer, naDateTimeOffsetValueLabel, options);
                return;
            default:
                throw new JsonException("Unsupported series type");
        }
    }

    public static void WriteCollection<T>(
        Utf8JsonWriter writer,
        IReadOnlyValueLabelCollection<T> labels,
        JsonSerializerOptions options)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(labels);

        var dataType = Series.GetDataType<T>();

        // Before anything is written: an empty collection has no value for the element writer to refuse.
        JsonExceptionHelper.ThrowIfWideInteger(dataType);
        JsonExceptionHelper.ThrowIfLengthExceedsSerializationLimit(labels.Count);

        writer.WriteStartObject();

        writer.WriteString(
            NumericsPropertyNames.DataType,
            Series.GetDataTypeLabel(dataType));

        writer.WriteNumber(
            NumericsPropertyNames.Length,
            labels.Count);

        if (labels.Count > 0)
        {
            writer.WritePropertyName(NumericsPropertyNames.Values);

            writer.WriteStartObject();

            foreach (var dataLabel in labels)
            {
                writer.WriteLabelName(dataLabel.Label);
                SeriesValuesJsonWriter.WriteValue(writer, dataLabel.Value, options);
            }

            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }
}
