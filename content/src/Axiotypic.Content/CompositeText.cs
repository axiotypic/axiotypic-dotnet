// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;

namespace Axiotypic.Content;

/// <summary>Reads the format that a compiler makes from an interpolated string, such as <c>Mean {0:F2}</c>.</summary>
internal static class CompositeText
{
    /// <summary>The text and the values, in order. A value without text is left out.</summary>
    /// <param name="text">The interpolated string.</param>
    /// <param name="options">The culture and the formatters for the values.</param>
    /// <param name="name">The public parameter that the string came in, for an error.</param>
    public static List<LinePart> Parse(FormattableString text, ContentOptions options, string name)
    {
        var parts = new List<LinePart>();
        var literal = new StringBuilder();
        var format = text.Format;
        for (var index = 0; index < format.Length; index++)
        {
            var character = format[index];
            if (character is not ('{' or '}'))
            {
                literal.Append(character);
                continue;
            }

            if (index + 1 < format.Length && format[index + 1] == character)
            {
                literal.Append(character);
                index++;
                continue;
            }

            var end = character is '{' ? format.IndexOf('}', index, StringComparison.Ordinal) : -1;
            if (end < 0)
            {
                throw Invalid();
            }

            var value = Value(format.AsSpan(index + 1, end - index - 1));
            index = end;
            if (value.Runs.IsEmpty)
            {
                // The text on both sides is then one piece, which can hold the two characters of a line break.
                continue;
            }

            parts.Add(new LinePart(literal.ToString(), IsLiteral: true));
            literal.Clear();
            parts.Add(new LinePart(value, IsLiteral: false));
        }

        parts.Add(new LinePart(literal.ToString(), IsLiteral: true));
        return parts;

        RichText Value(ReadOnlySpan<char> hole)
        {
            var colon = hole.IndexOf(':');
            var place = colon < 0 ? hole : hole[..colon];
            var comma = place.IndexOf(',');
            var width = 0;
            var argument = Digits((comma < 0 ? place : place[..comma]).TrimEnd(' '));
            if (argument >= text.ArgumentCount || hole.Contains('{'))
            {
                throw Invalid();
            }

            if (comma >= 0)
            {
                var alignment = place[(comma + 1)..].Trim(' ');
                width = alignment is ['-', .. var digits] ? -Digits(digits) : Digits(alignment);
            }

            return options.InLine(text.GetArgument(argument), width, colon < 0 ? null : hole[(colon + 1)..].ToString(), name);
        }

        // Like string.Format, stop before another digit once the number has reached a million.
        static int Digits(ReadOnlySpan<char> text) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value < 10_000_000
                && !text.Contains('\0') ? value : throw Invalid();

        static FormatException Invalid() => new("The format of the text is not valid.");
    }
}
