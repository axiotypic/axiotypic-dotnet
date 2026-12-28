// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml;

namespace Axiotypic.Drawing;

/// <summary>Prepares labels and generated descriptions for the SVG writer, and checks its prefix.</summary>
internal static class SvgText
{
    /// <summary>Puts U+FFFD in place of each character that XML does not allow.</summary>
    /// <remarks>Text can hold a control character or half of a surrogate pair when its outlines show a box there.</remarks>
    public static string ToXml(string text)
    {
        char[]? characters = null;
        for (var i = 0; i < text.Length; i++)
        {
            if (XmlConvert.IsXmlChar(text[i]))
            {
                continue;
            }

            if (i + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[i + 1], text[i]))
            {
                i++;
            }
            else
            {
                characters ??= text.ToCharArray();
                characters[i] = '\uFFFD';
            }
        }

        return characters is null ? text : new(characters);
    }

    /// <summary>Checks that a prefix can start an identifier, and that <c>url(#...)</c> can refer to it unescaped.</summary>
    /// <exception cref="ArgumentException">The prefix holds a character that is not allowed there.</exception>
    public static void CheckIdPrefix(string? prefix, string parameterName)
    {
        if (string.IsNullOrEmpty(prefix))
        {
            return;
        }

        if (!char.IsAsciiLetter(prefix[0]) || !prefix.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            throw new ArgumentException(
                "Start the prefix with an ASCII letter, and use only ASCII letters, digits, hyphens and underscores.",
                parameterName);
        }
    }
}
