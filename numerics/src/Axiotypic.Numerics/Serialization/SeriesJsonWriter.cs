// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

internal static class SeriesJsonWriter
{
    public static void Write(Utf8JsonWriter writer, IReadOnlySeries series, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(series);
        JsonExceptionHelper.ThrowIfWideInteger(series.DataType);
        JsonExceptionHelper.ThrowIfLengthExceedsSerializationLimit(series.Length);

        writer.WriteStartObject();

        if (series.Name is not null)
        {
            writer.WriteString(NumericsPropertyNames.Name, series.Name);
        }

        if (series.IsCategorical)
        {
            writer.WritePropertyName(NumericsPropertyNames.Categories);
            CategorySetJsonWriter.WriteCategorySet(writer, series.Categories, options);
        }

        if (series.HasValueLabels)
        {
            writer.WritePropertyName(NumericsPropertyNames.Labels);
            ValueLabelCollectionJsonWriter.WriteCollection(writer, series.ValueLabels, options);
        }

        writer.WritePropertyName(NumericsPropertyNames.Data);

        SeriesValuesJsonWriter.WriteValues(writer, series, options);

        writer.WriteEndObject();
    }
}
