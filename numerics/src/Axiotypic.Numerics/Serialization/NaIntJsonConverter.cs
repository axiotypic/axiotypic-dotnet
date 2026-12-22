// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> that reads and writes a <see cref="NaInt{T}"/> as a JSON number. NA is the
/// string <c>"NaN"</c>, which the serializer options must allow through
/// <see cref="JsonNumberHandling.AllowNamedFloatingPointLiterals"/>. Otherwise it fails with <see cref="JsonException"/>.
/// </summary>
/// <typeparam name="T">The underlying integer type.</typeparam>
public sealed class NaIntJsonConverter<T> : JsonConverter<NaInt<T>>
    where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
{
    /// <inheritdoc/>
    public override NaInt<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return DataPointCoordinateJson.TryRead<NaInt<T>>(ref reader, options, out var value)
            ? value
            : throw new JsonException($"The value is not valid for a {nameof(NaInt<>)}.");
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, NaInt<T> value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        DataPointCoordinateJson.Write(writer, value, options);
    }
}
