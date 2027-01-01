// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Numerics;

/// <summary>Prepares a value from the caller's data for an exception message.</summary>
internal static class MessageText
{
    /// <summary>The number of characters to show of a longer text, before its dots.</summary>
    public const int MaxLength = 64;

    /// <summary>Gets the text of a value, shortened, with control and format characters escaped.</summary>
    public static string Describe<T>(T value)
    {
        if (value is null)
        {
            return "null";
        }

        // The value may come from a document. Do not let it add lines or long text to a log.
        var source = $"{value}";
        var length = Math.Min(source.Length, MaxLength);
        if (length < source.Length && char.IsSurrogatePair(source, length - 1))
        {
            length--; // Do not show half of a character.
        }

        var text = new StringBuilder();
        foreach (var rune in source.AsSpan(0, length).EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator))
            {
                _ = text.Append(rune);
            }
            else if (rune.IsBmp)
            {
                _ = text.Append(CultureInfo.InvariantCulture, $"\\u{rune.Value:x4}");
            }
            else
            {
                _ = text.Append(CultureInfo.InvariantCulture, $"\\U{rune.Value:x8}");
            }
        }

        return length < source.Length ? $"{text}..." : text.ToString();
    }
}
