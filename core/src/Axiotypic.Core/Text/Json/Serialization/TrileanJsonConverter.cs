// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Text.Json.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> that reads and writes a <see cref="Trilean"/> as <c>true</c>, <c>false</c> or
/// <c>null</c>, where <c>null</c> is <see cref="Trilean.Na"/>.
/// </summary>
public sealed class TrileanJsonConverter : JsonConverter<Trilean>
{
    /// <inheritdoc/>
    public override bool HandleNull => true;

    /// <inheritdoc/>
    public override Trilean Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType switch
        {
            JsonTokenType.True => Trilean.True,
            JsonTokenType.False => Trilean.False,
            JsonTokenType.Null => Trilean.Na,
            _ => throw new JsonException("Expected boolean or null value."),
        };
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, Trilean value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        if (value.IsNa)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteBooleanValue(value.IsTrue);
        }
    }
}
