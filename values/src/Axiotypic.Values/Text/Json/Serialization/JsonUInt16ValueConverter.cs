// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Values.Text.Json.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> that reads and writes <typeparamref name="TValue"/> as a JSON number
/// using its underlying <see cref="ushort"/> representation.
/// </summary>
public class JsonUInt16ValueConverter<TValue> : JsonConverter<TValue>
    where TValue : struct, IValue<TValue, ushort>
{
    /// <inheritdoc/>
    public override TValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return JsonNumberValue.Create<TValue, ushort>(reader.GetUInt16());
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, TValue value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteNumberValue(JsonNumberValue.GetNumber<TValue, ushort>(value));
    }
}
