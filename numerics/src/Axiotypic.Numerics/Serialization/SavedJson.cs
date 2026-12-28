// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Encodings.Web;
using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

/// <summary>Writes the values that <see cref="SavedField"/> reads.</summary>
internal static class SavedJson
{
    public const string ArrayField = "array";
    public const string NaN = "NaN";
    public const string PositiveInfinity = "Infinity";
    public const string NegativeInfinity = "-Infinity";

    /// <summary>Gets the options for a manifest, which keep text such as <c>β</c> readable.</summary>
    /// <remarks>The manifest is UTF-8 JSON. Do not embed it directly in HTML or a script.</remarks>
    public static JsonWriterOptions Options { get; } = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Rejects half of a surrogate pair, which the JSON writer would replace with another character.</summary>
    public static void CheckText(string text, string place)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (!char.IsSurrogate(text[i]))
            {
                continue;
            }

            if (!char.IsSurrogatePair(text, i))
            {
                throw SavedFileError.Save(SavedFileError.InvalidText, $"{place} has an unpaired surrogate.");
            }

            i++;
        }
    }

    /// <summary>Writes a number in the shortest form that gives the same value back.</summary>
    public static void WriteFiniteNumber(Utf8JsonWriter writer, string name, double value)
    {
        if (!double.IsFinite(value))
        {
            throw SavedFileError.Save(SavedFileError.InvalidValue, $"The field '{name}' must be finite.");
        }

        writer.WriteNumber(name, value);
    }

    /// <summary>Writes a number, or the text for one that JSON does not have.</summary>
    public static void WriteNumber(Utf8JsonWriter writer, string name, double value)
    {
        if (double.IsFinite(value))
        {
            writer.WriteNumber(name, value);
            return;
        }

        writer.WriteString(name, double.IsNaN(value) ? NaN : value > 0 ? PositiveInfinity : NegativeInfinity);
    }

    /// <summary>Writes a reference to an array as <c>{ "array": "name" }</c>.</summary>
    public static void WriteReference(Utf8JsonWriter writer, string name, string array)
    {
        writer.WriteStartObject(name);
        writer.WriteString(ArrayField, array);
        writer.WriteEndObject();
    }
}
