// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;

namespace Axiotypic.Content;

/// <summary>Reads the format that a compiler makes from an interpolated string, such as <c>Mean {0:F2}</c>.</summary>
internal static class CompositeText
{
    /// <summary>The text and the values, in order.</summary>
    public static List<LinePart> Parse(FormattableString text, ContentOptions options)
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

            parts.Add(new LinePart(literal.ToString(), IsLiteral: true));
            literal.Clear();
            parts.Add(new LinePart(Value(format.AsSpan(index + 1, end - index - 1)), IsLiteral: false));
            index = end;
        }

        parts.Add(new LinePart(literal.ToString(), IsLiteral: true));
        return parts;

        RichText Value(ReadOnlySpan<char> hole)
        {
            var colon = hole.IndexOf(':');
            var place = colon < 0 ? hole : hole[..colon];
            var comma = place.IndexOf(',');
            var width = 0;
            if (!int.TryParse(comma < 0 ? place : place[..comma], NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out var argument)
                || argument >= text.ArgumentCount
                || (comma >= 0 && !int.TryParse(place[(comma + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out width)))
            {
                throw Invalid();
            }

            return options.InLine(text.GetArgument(argument), width, colon < 0 ? null : hole[(colon + 1)..].ToString());
        }

        static FormatException Invalid() => new("The format of the text is not valid.");
    }
}
