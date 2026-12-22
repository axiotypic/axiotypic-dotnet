// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text;
using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// Extension methods for <see cref="Utf8JsonWriter"/> that write the element types of this library.
/// </summary>
internal static class NumericsUtf8JsonWriterExtensions
{
    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// Writes the specified <typeparamref name="T"/> value as a JSON number. A <see cref="DateTime64"/>
    /// is written as its total milliseconds.
    /// </summary>
    /// <remarks>
    /// It writes <see cref="DateTime64"/> itself and passes every other type to
    /// <see cref="NumberValueJsonWriter.WriteNumberValue{T}(Utf8JsonWriter, T, bool)"/>.
    /// </remarks>
    /// <param name="writer">The writer.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="allowNamedFloatingPointLiterals">
    /// When <see langword="true"/>, NaN and infinity values for floating-point types are written as JSON
    /// strings using their named representations.
    /// </param>
    public static void WriteNumberValue<T>(
        this Utf8JsonWriter writer,
        T value,
        bool allowNamedFloatingPointLiterals = false)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(writer);

        if (value is DateTime64 dateTime64)
        {
            writer.WriteNumberValue(dateTime64.TotalMilliseconds);
        }
        else
        {
            NumberValueJsonWriter.WriteNumberValue(writer, value, allowNamedFloatingPointLiterals);
        }
    }

    /// <summary>
    /// Writes the specified <see cref="INaValue{TSelf, T}"/> numeric value: a JSON null when it is NA,
    /// and otherwise as <see cref="WriteNumberValue{T}(Utf8JsonWriter, T, bool)"/> writes it.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="allowNamedFloatingPointLiterals">
    /// When <see langword="true"/>, NaN and infinity values for floating-point types are written as JSON
    /// strings using their named representations.
    /// </param>
    public static void WriteNullableNumberValue<TSelf, T>(
        this Utf8JsonWriter writer,
        TSelf value,
        bool allowNamedFloatingPointLiterals = false)
        where T : struct, INumber<T>
        where TSelf : struct, INaValue<TSelf, T>
    {
        ArgumentNullException.ThrowIfNull(writer);

        if (value.IsNa)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteNumberValue(value.Value, allowNamedFloatingPointLiterals);
        }
    }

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
            writer.WriteString(NumericsPropertyNames.Name, CheckText(name));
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
