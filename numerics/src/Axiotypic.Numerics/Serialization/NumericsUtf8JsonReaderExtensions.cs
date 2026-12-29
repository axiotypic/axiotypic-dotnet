// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// Reads text for the JSON converters.
/// </summary>
internal static class NumericsUtf8JsonReaderExtensions
{
    /// <summary>Gets the text of the current string, property name or null.</summary>
    /// <exception cref="JsonException">The text is not valid UTF-8, or it escapes half of a surrogate pair.</exception>
    public static string? GetText(this ref Utf8JsonReader reader)
    {
        try
        {
            return reader.GetString();
        }
        catch (InvalidOperationException ex)
        {
            throw new JsonException("Invalid string encoding.", ex);
        }
    }

    /// <summary>
    /// Copies the text of the current string to <paramref name="buffer"/> and returns its length. It returns 0 for
    /// text with more bytes than the buffer has characters.
    /// </summary>
    /// <exception cref="JsonException">The text is not valid UTF-8, or it escapes half of a surrogate pair.</exception>
    public static int CopyShortText(this ref Utf8JsonReader reader, scoped Span<char> buffer)
    {
        var bytes = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        if (bytes > buffer.Length)
        {
            return 0;
        }

        try
        {
            return reader.CopyString(buffer);
        }
        catch (InvalidOperationException ex)
        {
            throw new JsonException("Invalid string encoding.", ex);
        }
    }
}
