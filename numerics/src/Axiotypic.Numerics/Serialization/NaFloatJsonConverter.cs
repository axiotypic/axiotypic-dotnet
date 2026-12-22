// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> that reads and writes a <see cref="NaFloat{T}"/> as a JSON number. NA is the
/// string <c>"NaN"</c> and an infinity is <c>"Infinity"</c> or <c>"-Infinity"</c>. The serializer options must allow
/// these through <see cref="JsonNumberHandling.AllowNamedFloatingPointLiterals"/>. Otherwise they fail with
/// <see cref="JsonException"/>.
/// </summary>
/// <typeparam name="T">The underlying floating-point type.</typeparam>
public sealed class NaFloatJsonConverter<T> : JsonConverter<NaFloat<T>>
    where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <inheritdoc/>
    public override NaFloat<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return DataPointCoordinateJson.TryRead<NaFloat<T>>(ref reader, options, out var value)
            ? value
            : throw new JsonException($"The value is not valid for a {nameof(NaFloat<>)}.");
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, NaFloat<T> value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        DataPointCoordinateJson.Write(writer, value, options);
    }
}
