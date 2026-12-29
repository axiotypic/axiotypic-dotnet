// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Serialization;

internal static class ValueLabelCollectionJsonWriter
{
    public static void WriteCollection(
        Utf8JsonWriter writer,
        IReadOnlyValueLabelCollection labels,
        JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(labels);

        // The interface does not name the value type, so ask each codec.
        foreach (var codec in SeriesJsonCodec.All)
        {
            if (codec.TryWriteLabels(writer, labels, options))
            {
                return;
            }
        }

        throw labels is IReadOnlyValueLabelCollection<Int128>
                or IReadOnlyValueLabelCollection<UInt128>
                or IReadOnlyValueLabelCollection<NaInt<Int128>>
                or IReadOnlyValueLabelCollection<NaInt<UInt128>>
            ? JsonExceptionHelper.WideIntegerNotSupported()
            : new JsonException("Unsupported series type");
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
            DataFramePropertyNames.DataType,
            Series.GetDataTypeLabel(dataType));

        writer.WriteNumber(
            DataFramePropertyNames.Length,
            labels.Count);

        if (labels.Count > 0)
        {
            writer.WritePropertyName(DataFramePropertyNames.Values);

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
