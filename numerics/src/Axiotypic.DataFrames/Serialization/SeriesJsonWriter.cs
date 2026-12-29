// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.DataFrames.Serialization;

internal static class SeriesJsonWriter
{
    public static void Write(Utf8JsonWriter writer, IReadOnlySeries series, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(series);
        JsonExceptionHelper.ThrowIfWideInteger(series.DataType);
        JsonExceptionHelper.ThrowIfLengthExceedsSerializationLimit(series.Length);

        writer.WriteStartObject();

        writer.WriteName(series.Name);

        if (series.IsCategorical)
        {
            writer.WritePropertyName(DataFramePropertyNames.Categories);
            CategorySetJsonWriter.WriteCategorySet(writer, series.Categories, options);
        }

        if (series.HasValueLabels)
        {
            writer.WritePropertyName(DataFramePropertyNames.Labels);
            ValueLabelCollectionJsonWriter.WriteCollection(writer, series.ValueLabels, options);
        }

        writer.WritePropertyName(DataFramePropertyNames.Data);

        SeriesValuesJsonWriter.WriteValues(writer, series, options);

        writer.WriteEndObject();
    }
}
