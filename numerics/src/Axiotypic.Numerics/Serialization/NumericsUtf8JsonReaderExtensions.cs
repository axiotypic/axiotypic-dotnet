// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// Reads schema names and text for the JSON converters.
/// </summary>
internal static class NumericsUtf8JsonReaderExtensions
{
    // The property names and data types that the schema defines. Each is at the index of its length.
    private static readonly string[][] s_knownNames =
        GroupByLength([.. NumericsPropertyNames.All, .. Series.DataTypeLabels]);

    /// <summary>Gets the current property name or data type. A name that the schema defines creates no string.</summary>
    /// <exception cref="JsonException">The name is too long or contains a character that is not printable ASCII.</exception>
    public static string GetSchemaName(this ref Utf8JsonReader reader)
    {
        // These are the bytes as written. An escaped name differs from every known name, and is decoded below.
        if (!reader.HasValueSequence && FindKnownName(reader.ValueSpan) is { } known)
        {
            return known;
        }

        // Schema names are short ASCII tokens. Bound both the allocation and the text in diagnostics.
        // A single ASCII character can take six bytes when escaped as a JSON Unicode sequence.
        const int MaxLength = 64;
        var bytes = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        if (bytes <= MaxLength * 6 && reader.GetText() is { Length: <= MaxLength } name
            && !name.AsSpan().ContainsAnyExceptInRange(' ', '~'))
        {
            return name;
        }

        throw new JsonException("Expected a short, printable ASCII property name or data type.");
    }

    private static string? FindKnownName(ReadOnlySpan<byte> text)
    {
        if (text.Length < s_knownNames.Length)
        {
            foreach (var name in s_knownNames[text.Length])
            {
                if (Ascii.Equals(text, name))
                {
                    return name;
                }
            }
        }

        return null;
    }

    private static string[][] GroupByLength(string[] names)
    {
        var groups = new string[names.Max(static name => name.Length) + 1][];
        for (var length = 0; length < groups.Length; length++)
        {
            groups[length] = [.. names.Where(name => name.Length == length)];
        }

        return groups;
    }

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
