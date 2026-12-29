// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.Unicode;

namespace Axiotypic.Language.Annotations;

/// <summary>
/// Records the position of a parse error. Only a caller that throws needs to format a message.
/// </summary>
/// <param name="Field">The position of the field that is not valid, starting at 0, or -1 if the row does not have ten
/// fields.</param>
/// <param name="Line">The line in the parsed text, starting at 0.</param>
/// <param name="ExpectedWord">The number of the word that should come next, or 0 if the numbering is not the problem.</param>
internal readonly record struct ConlluError(int Field, int Line = 0, int ExpectedWord = 0)
{
    public const int IdField = 0;

    private static readonly string[] s_fieldNames =
        ["ID", "FORM", "LEMMA", "UPOS", "XPOS", "FEATS", "HEAD", "DEPREL", "DEPS", "MISC"];

    /// <summary>
    /// Describes the error to a person.
    /// </summary>
    /// <param name="text">The text that was parsed.</param>
    public string Describe(ReadOnlySpan<char> text)
    {
        var line = 0;

        while (ConlluText.TryReadLine(ref text, out var row))
        {
            if (line++ == Line)
            {
                return DescribeRow(row);
            }
        }

        return DescribeRow(default);
    }

    private string DescribeRow(ReadOnlySpan<char> row)
    {
        var count = row.Count('\t') + 1;

        if (count != s_fieldNames.Length)
        {
            return string.Create(
                CultureInfo.InvariantCulture, $"Expected {s_fieldNames.Length} columns separated by tabs, but found {count}.");
        }

        var field = 0;

        foreach (var range in row.Split('\t'))
        {
            if (field == Field)
            {
                var value = row[range];
                if (!Utf16.IsValid(value))
                {
                    return $"{s_fieldNames[field]} contains half of a surrogate pair.";
                }

                var expected = ExpectedWord > 0
                    ? string.Create(CultureInfo.InvariantCulture, $" Expected word {ExpectedWord}.")
                    : "";

                return CanShowValue(value)
                    ? $"{s_fieldNames[field]} '{value}' is not valid.{expected}"
                    : $"{s_fieldNames[field]} is not valid.{expected}";
            }

            field++;
        }

        return "The row is not valid.";
    }

    private static bool CanShowValue(ReadOnlySpan<char> value)
    {
        // Keep diagnostics on one line and avoid copying arbitrarily long fields into exceptions.
        const int maxFieldLengthInMessage = 128;
        if (value.Length > maxFieldLengthInMessage)
        {
            return false;
        }

        // A direction override in the input can change how the rest of the message is displayed.
        foreach (var rune in value.EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                return false;
            }
        }

        return true;
    }
}
