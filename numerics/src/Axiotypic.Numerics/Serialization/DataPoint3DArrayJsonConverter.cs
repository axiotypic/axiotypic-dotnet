// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// JSON converter that serialises a <see cref="DataPoint3D{T}"/> as a three-element
/// array <c>[x, y, z]</c>.
/// </summary>
/// <remarks>
/// A coordinate that is NaN or infinite is written as the string <c>"NaN"</c>, <c>"Infinity"</c> or
/// <c>"-Infinity"</c>, and read back from one, when the serializer options allow named floating-point
/// literals. Otherwise it fails with <see cref="JsonException"/>.
/// </remarks>
/// <typeparam name="T">The coordinate value type.</typeparam>
public class DataPoint3DArrayJsonConverter<T> : JsonConverter<DataPoint3D<T>>
    where T : struct, INumber<T>
{
    /// <inheritdoc />
    public override DataPoint3D<T> Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JsonException("Expected the start of an array.");
        }

        if (!reader.Read() || !DataPointCoordinateJson.TryRead<T>(ref reader, options, out var x))
        {
            throw new JsonException("Failed to read x value.");
        }

        if (!reader.Read() || !DataPointCoordinateJson.TryRead<T>(ref reader, options, out var y))
        {
            throw new JsonException("Failed to read y value.");
        }

        if (!reader.Read() || !DataPointCoordinateJson.TryRead<T>(ref reader, options, out var z))
        {
            throw new JsonException("Failed to read z value.");
        }

        if (!reader.Read() || reader.TokenType != JsonTokenType.EndArray)
        {
            throw new JsonException("Expected the end of an array.");
        }

        return new DataPoint3D<T>(x, y, z);
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, DataPoint3D<T> value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        writer.WriteStartArray();
        DataPointCoordinateJson.Write(writer, value.X, options);
        DataPointCoordinateJson.Write(writer, value.Y, options);
        DataPointCoordinateJson.Write(writer, value.Z, options);
        writer.WriteEndArray();
    }
}
