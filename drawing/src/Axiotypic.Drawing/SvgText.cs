// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml;

namespace Axiotypic.Drawing;

/// <summary>Prepares labels and generated descriptions for the SVG writer.</summary>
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
}
