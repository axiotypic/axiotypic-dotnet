// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text.Json.Serialization;
using Axiotypic.Values.Primitives;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Values.Text;

/// <summary>
/// Represents a search pattern of letters, digits, whitespace and the symbols <c>* ( ) " &amp; ! |</c>.
/// </summary>
/// <remarks>
/// Only the characters and the length are checked, so quotes and parentheses may not match. Pass the value to a database
/// as a query parameter, and expect it to reject some values.
/// </remarks>
[EquatableValue]
[JsonConverter(typeof(JsonSpanSerializableValueConverter<ContainsPattern, CharSequence>))]
public readonly partial struct ContainsPattern : IEquatableValue<ContainsPattern, CharSequence>
{
    private static readonly SearchValues<char> s_validSymbols =
        SearchValues.Create(['*', '(', ')', '"', '&', '!', '|']);

    /// <summary>
    /// The maximum number of characters in a serialized <see cref="ContainsPattern"/>.
    /// </summary>
    public static int MaxSerializedCharLength => 128;

    /// <summary>
    /// Indicates whether the specified value is a valid <see cref="ContainsPattern"/> — non-empty,
    /// no longer than <see cref="MaxSerializedCharLength"/>, and consisting only of letters, digits,
    /// whitespace, or the symbols <c>* ( ) " &amp; ! |</c>.
    /// </summary>
    public static bool IsValidValue(CharSequence value)
    {
        if (value.IsEmpty || value.Length > MaxSerializedCharLength)
        {
            return false;
        }

        foreach (var c in value.Span)
        {
            if (char.IsLetterOrDigit(c) || char.IsWhiteSpace(c) || s_validSymbols.Contains(c))
            {
                continue;
            }

            return false;
        }

        return true;
    }
}
