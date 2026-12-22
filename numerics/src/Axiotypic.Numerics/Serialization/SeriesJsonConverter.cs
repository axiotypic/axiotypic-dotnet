// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// JSON converter for <see cref="Series"/> and any concrete <see cref="Series{T}"/>.
/// Delegates to <see cref="SeriesJsonReader"/> and <see cref="SeriesJsonWriter"/>.
/// </summary>
public class SeriesJsonConverter : JsonConverter<Series>
{
    /// <summary>The default instance, configured with <see cref="SeriesJsonFormat"/>'s default value.</summary>
    public static SeriesJsonConverter Default { get; } = new();

    /// <summary>Creates a converter using the default <see cref="SeriesJsonFormat"/>.</summary>
    public SeriesJsonConverter() : this(default)
    {
    }

    /// <summary>Creates a converter using the supplied <paramref name="format"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not a defined value.</exception>
    public SeriesJsonConverter(SeriesJsonFormat format = default)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(format, SeriesJsonFormat.Default);
        Format = format;
    }

    /// <summary>Gets the format used to read/write series.</summary>
    public SeriesJsonFormat Format { get; }

    /// <inheritdoc />
    public override bool CanConvert(Type typeToConvert)
    {
        Debug.Assert(typeToConvert is not null);
        return typeToConvert.IsAssignableTo(typeof(Series));
    }

    /// <inheritdoc />
    public override Series? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(typeToConvert);

        var result = SeriesJsonReader.Read(ref reader, options);

        if (result is not null && !typeToConvert.IsInstanceOfType(result))
        {
            throw new JsonException($"Deserialized series of type '{result.GetType()}' cannot be assigned to '{typeToConvert}'.");
        }

        return result;
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, Series value, JsonSerializerOptions options)
    {
        SeriesJsonWriter.Write(writer, value, options);
    }
}
