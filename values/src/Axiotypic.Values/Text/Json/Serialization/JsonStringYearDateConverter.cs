// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Values.Text.Json.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> that reads and writes <see cref="YearDate"/>. Empty values
/// are written as empty strings, and the legacy number 1 is also read as empty. Year-only
/// values are written as numbers, except year 1, which is written as "0001". Full dates
/// are written as invariant-culture strings.
/// </summary>
public class JsonStringYearDateConverter : JsonConverter<YearDate>
{
    /// <summary>
    /// A shared default instance of the converter.
    /// </summary>
    public static readonly JsonStringYearDateConverter Default = new();

    /// <inheritdoc/>
    public override YearDate Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            // Range-checked first: the constructor's ArgumentOutOfRangeException would escape request
            // body binding as a 500 rather than a 400.
            if (reader.TryGetInt32(out var y) && y >= DateOnly.MinValue.Year && y <= DateOnly.MaxValue.Year)
            {
                // Older writers used the number 1 for YearDate.Empty.
                return y == 1 ? YearDate.Empty : new(y);
            }
        }

        if (reader.TokenType == JsonTokenType.String)
        {
            var d = JsonEscapedValue.GetPaddedString<YearDate>(ref reader);
            if (d.Length == 0)
            {
                return YearDate.Empty;
            }

            if (YearDate.TryParse(d, CultureInfo.InvariantCulture, out var yearDate))
            {
                return yearDate;
            }
        }

        throw new JsonException($"Invalid {nameof(YearDate)} value.");
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, YearDate value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        if (value.HasYearOnly && value.Year != 1)
        {
            writer.WriteNumberValue(value.Year);
        }
        else
        {
            writer.WriteStringValue(value.ToString(null, CultureInfo.InvariantCulture));
        }
    }
}
