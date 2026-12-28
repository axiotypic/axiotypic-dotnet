// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// JSON converter for <see cref="ReadOnlySeries"/>. Reads via
/// <see cref="SeriesJsonReader"/> and wraps the result as read-only.
/// </summary>
public sealed class ReadOnlySeriesJsonConverter : JsonConverter<ReadOnlySeries>
{
    /// <inheritdoc />
    public override bool CanConvert(Type typeToConvert)
    {
        Debug.Assert(typeToConvert is not null);
        return typeToConvert.IsAssignableTo(typeof(ReadOnlySeries));
    }

    /// <inheritdoc />
    public override ReadOnlySeries? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(typeToConvert);

        // The reader has just created the series and checked its categories, and nothing else can have written to it.
        var result = SeriesJsonReader.Read(ref reader)?.AsReadOnlyUnchecked();

        if (result is not null && !typeToConvert.IsInstanceOfType(result))
        {
            throw new JsonException($"Deserialized series of type '{result.GetType()}' cannot be assigned to '{typeToConvert}'.");
        }

        return result;
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, ReadOnlySeries value, JsonSerializerOptions options)
    {
        Debug.Assert(value is not null);
        SeriesJsonWriter.Write(writer, value, options);
    }
}
