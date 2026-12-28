// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;

namespace Axiotypic.Content;

/// <summary>Encodes text for HTML.</summary>
internal static class HtmlText
{
    /// <summary>One line of text that has no meaning in an element or between the quotation marks of an attribute.</summary>
    /// <param name="text">The text. A character that acts on a terminal shows as an escape, as in every other format.</param>
    /// <param name="encoding">The encoding of the output.</param>
    public static string Line(string text, Encoding encoding) => Encode(DisplayText.Escape(text), encoding);

    /// <summary>The same for a piece of text. A direction mark of a number or a date stays.</summary>
    public static string Line(TextRun run, Encoding encoding) => Encode(DisplayText.Of(run), encoding);

    /// <summary>The same for text that holds no control character other than line breaks and tabs.</summary>
    public static string Encode(string text, Encoding encoding)
    {
        // The page says that it is UTF-8. A reference is ASCII, so it is right in an output that is not Unicode.
        var isAscii = !DisplayText.HasEveryCharacter(encoding);
        if (!text.AsSpan().ContainsAny("&<>\"'") && !(isAscii && !Ascii.IsValid(text)))
        {
            return text;
        }

        var encoded = new StringBuilder(text.Length + 16);
        foreach (var rune in text.EnumerateRunes())
        {
            _ = rune.Value switch
            {
                '&' => encoded.Append("&amp;"),
                '<' => encoded.Append("&lt;"),
                '>' => encoded.Append("&gt;"),
                '"' => encoded.Append("&quot;"),
                '\'' => encoded.Append("&#39;"),
                > 0x7F when isAscii => encoded.Append(CultureInfo.InvariantCulture, $"&#x{rune.Value:X};"),
                _ => encoded.Append(rune),
            };
        }

        return encoded.ToString();
    }
}
