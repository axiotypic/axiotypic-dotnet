// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Values.Units;

namespace Axiotypic.Values.Text.Json.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> that reads and writes <see cref="Mass"/> as a JSON string
/// with a unit. It writes grams, such as <c>"2500g"</c>, and reads any unit that <see cref="UnitOfMass"/> can parse.
/// The amount uses the invariant culture. Group separators are refused, so <c>"2,5 kg"</c> is an error.
/// </summary>
public class JsonStringMassConverter : JsonConverter<Mass>
{
    /// <summary>
    /// A shared default instance of the converter.
    /// </summary>
    public static readonly JsonStringMassConverter Default = new();

    /// <inheritdoc/>
    public override Mass Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            var value = JsonEscapedValue.GetPaddedString<Mass>(ref reader);

            if (Mass.TryParse(value, QuantityText.JsonStyle, CultureInfo.InvariantCulture, out var mass))
            {
                return mass;
            }
        }

        throw new JsonException();
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, Mass value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.ToStringInvariant());
    }
}
