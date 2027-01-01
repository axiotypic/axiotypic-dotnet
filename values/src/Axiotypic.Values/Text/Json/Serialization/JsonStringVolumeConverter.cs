// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Values.Units;

namespace Axiotypic.Values.Text.Json.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> that reads and writes <see cref="Volume"/> as a JSON string
/// in its own units, such as <c>"2 L"</c>. The default value, which has no units, is the empty string.
/// The amount uses the invariant culture. Group separators are refused, so <c>"2,5 L"</c> is an error.
/// </summary>
/// <remarks>
/// A volume in a custom unit is written in microliters, because only the built-in units can be read.
/// </remarks>
public class JsonStringVolumeConverter : JsonConverter<Volume>
{
    /// <summary>
    /// A shared default instance of the converter.
    /// </summary>
    public static readonly JsonStringVolumeConverter Default = new();

    /// <inheritdoc/>
    public override Volume Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            var value = JsonEscapedValue.GetPaddedString<Volume>(ref reader);

            if (value.Length == 0)
            {
                return default;
            }

            if (Volume.TryParse(value, QuantityText.JsonStyle, CultureInfo.InvariantCulture, out var volume))
            {
                return volume;
            }
        }

        throw new JsonException();
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, Volume value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        // The reader knows only the built-in units, and a custom unit can reuse the abbreviation of one. Equality compares
        // microliters, so the volume that is read back equals this one.
        var text = value.Units is { } units && !IsBuiltIn(units)
            ? value.ToString(null, CultureInfo.InvariantCulture, UnitOfVolume.Microliter)
            : value.ToString(null, CultureInfo.InvariantCulture);

        writer.WriteStringValue(text);
    }

    private static bool IsBuiltIn(UnitOfVolume units)
    {
        return UnitOfVolume.TryParse(units.Abbreviation, out var builtIn) && builtIn == units;
    }
}
