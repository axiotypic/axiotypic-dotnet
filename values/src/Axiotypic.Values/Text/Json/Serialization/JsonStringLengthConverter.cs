// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Values.Units;

namespace Axiotypic.Values.Text.Json.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> that reads and writes <see cref="Length"/> as a JSON string
/// with a unit. It writes millimeters, such as <c>"1500 mm"</c>, and reads any unit that <see cref="UnitOfLength"/>
/// can parse. The amount uses the invariant culture. Group separators are refused, so <c>"2,5 m"</c> is an error.
/// </summary>
public class JsonStringLengthConverter : JsonConverter<Length>
{
    /// <summary>
    /// A shared default instance of the converter.
    /// </summary>
    public static readonly JsonStringLengthConverter Default = new();

    /// <inheritdoc/>
    public override Length Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            var value = JsonEscapedValue.GetPaddedString<Length>(ref reader);

            if (Length.TryParse(value, QuantityText.JsonStyle, CultureInfo.InvariantCulture, out var result))
            {
                return result;
            }
        }

        throw new JsonException();
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, Length value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.ToStringInvariant());
    }
}
