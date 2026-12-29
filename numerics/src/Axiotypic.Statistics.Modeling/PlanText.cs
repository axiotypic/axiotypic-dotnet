// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Checks the names in a plan, and writes the values in its messages the same way in every culture.</summary>
internal static class PlanText
{
    /// <summary>The length of the longest part of a text that <see cref="Shorten"/> shows.</summary>
    /// <remarks>A plan can come from someone else, so its names and values can be long.</remarks>
    public const int MostShown = 60;

    /// <summary>Requires a name that is not blank and that a file can hold exactly.</summary>
    public static string Require(string name, string parameter)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name, parameter);
        for (var i = 0; i < name.Length; i++)
        {
            if (char.IsSurrogatePair(name, i))
            {
                i++;
            }
            else if (char.IsSurrogate(name[i]))
            {
                throw new ArgumentException("The text has an unpaired surrogate.", parameter);
            }
        }

        return name;
    }

    /// <summary>Writes a value for a message. Text gets quotation marks, and each control character is escaped.</summary>
    /// <remarks>A value can come from a data file, and a message can go to a terminal or a log.</remarks>
    public static string Show<T>(T value) where T : notnull => value switch
    {
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
        bool truth => truth ? "true" : "false",
        _ => $"'{Escape(value.ToString() ?? "")}'",
    };

    /// <summary>Gets a part of the text that is not too long, with dots for what it leaves out.</summary>
    public static string Shorten(string text, int start = 0)
    {
        if (start == 0 && text.Length <= MostShown)
        {
            return text;
        }

        // A name can have a surrogate pair at the end of the part.
        var end = Math.Min(text.Length, start + MostShown);
        if (end < text.Length && char.IsHighSurrogate(text[end - 1]))
        {
            end--;
        }

        return $"{(start > 0 ? "..." : "")}{text.AsSpan(start, end - start)}{(end < text.Length ? "..." : "")}";
    }

    /// <summary>Escapes controls and changes of text direction for a terminal or log.</summary>
    public static string Escape(string text) => Escape(text, forDisplay: true);

    // A version 1 file stores controls as escapes but keeps direction marks. Changing them on load
    // could make two different environments appear equal to a replay.
    public static string ForRecord(string text) => Escape(text, forDisplay: false);

    private static string Escape(string text, bool forDisplay)
    {
        var result = new StringBuilder(text.Length);
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (forDisplay && char.IsSurrogate(character))
            {
                if (char.IsSurrogatePair(text, index))
                {
                    result.Append(character).Append(text[++index]);
                }
                else
                {
                    result.Append('\uFFFD');
                }
            }
            else if (char.IsControl(character) || character is '\u2028' or '\u2029' ||
                (forDisplay && character is '\u061C' or '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069')))
            {
                result.Append(CultureInfo.InvariantCulture, $"\\u{(int)character:X4}");
            }
            else
            {
                result.Append(character);
            }
        }

        return result.ToString();
    }
}
