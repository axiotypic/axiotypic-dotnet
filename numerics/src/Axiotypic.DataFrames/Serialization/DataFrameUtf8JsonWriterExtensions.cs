// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.Json;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>Writes the text of a frame or a series: its elements, its labels and its name.</summary>
internal static class DataFrameUtf8JsonWriterExtensions
{
    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Writes <paramref name="value"/> as a JSON string of one character.</summary>
    /// <exception cref="JsonException">
    /// <paramref name="value"/> is half of a surrogate pair. A JSON string cannot carry it alone, and
    /// writing it would silently replace it with U+FFFD.
    /// </exception>
    public static void WriteCharValue(this Utf8JsonWriter writer, char value)
    {
        ArgumentNullException.ThrowIfNull(writer);

        if (char.IsSurrogate(value))
        {
            throw new JsonException("A lone surrogate character cannot be written as a JSON string.");
        }

        writer.WriteStringValue(new ReadOnlySpan<char>(in value));
    }

    /// <summary>Writes <paramref name="value"/> as a JSON string.</summary>
    /// <exception cref="JsonException"><paramref name="value"/> is null or has half of a surrogate pair.</exception>
    public static void WriteTextValue(this Utf8JsonWriter writer, string? value)
    {
        writer.WriteStringValue(CheckText(value ?? throw JsonExceptionHelper.NullString()));
    }

    /// <summary>Writes <paramref name="label"/> as a property name.</summary>
    /// <exception cref="JsonException"><paramref name="label"/> has half of a surrogate pair.</exception>
    public static void WriteLabelName(this Utf8JsonWriter writer, string label)
    {
        writer.WritePropertyName(CheckText(label));
    }

    /// <summary>Writes the name of a series, a frame or a collection, unless it is null.</summary>
    /// <exception cref="JsonException"><paramref name="name"/> has half of a surrogate pair.</exception>
    public static void WriteName(this Utf8JsonWriter writer, string? name)
    {
        if (name is not null)
        {
            writer.WriteString(DataFramePropertyNames.Name, CheckText(name));
        }
    }

    // The writer would replace half of a surrogate pair with U+FFFD, as for a char. That changes the
    // text and can make two categories or labels the same.
    private static string CheckText(string text)
    {
        try
        {
            _ = s_strictUtf8.GetByteCount(text);
            return text;
        }
        catch (EncoderFallbackException ex)
        {
            throw new JsonException("Text with a lone surrogate character cannot be written as a JSON string.", ex);
        }
    }
}
