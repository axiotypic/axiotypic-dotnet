// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Values.Text.Json.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> that reads and writes <typeparamref name="TValue"/> as a JSON number
/// using its underlying <see cref="uint"/> representation. A property name holds the same number in quotes.
/// </summary>
/// <remarks>
/// A property name must be spelled as a JSON number, so it cannot have a leading plus sign, white space or redundant
/// leading zeros. An integer cannot have a fraction or an exponent.
/// A derived converter that writes values in another form must also override <see cref="ReadAsPropertyName"/> and
/// <see cref="WriteAsPropertyName"/>, or its keys stay numbers.
/// </remarks>
public class JsonUInt32ValueConverter<TValue> : JsonConverter<TValue>
    where TValue : struct, IValue<TValue, uint>
{
    /// <inheritdoc/>
    public override TValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return JsonNumberValue.Create<TValue, uint>(reader.GetUInt32());
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, TValue value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteNumberValue(JsonNumberValue.GetNumber<TValue, uint>(value));
    }

    /// <inheritdoc/>
    /// <exception cref="JsonException">
    /// The reader is not at a property name, or the name is not a number that <typeparamref name="TValue"/> accepts.
    /// </exception>
    public override TValue ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return JsonNumberValue.ReadPropertyName<TValue, uint>(
            ref reader, JsonNumberValue.MaxIntegerLength, static (ref number, out value) => number.TryGetUInt32(out value));
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="value"/> is a zero that <typeparamref name="TValue"/> does not accept.
    /// </exception>
    public override void WriteAsPropertyName(Utf8JsonWriter writer, TValue value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        JsonNumberValue.WritePropertyName(writer, value, JsonMetadataServices.UInt32Converter, options);
    }
}
