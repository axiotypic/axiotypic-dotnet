// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Language.Annotations;

internal static class ConlluText
{
    /// <summary>
    /// Takes the next line from <paramref name="text"/>. Splits only at CR, LF and CRLF, because a field can
    /// contain the other line breaks that <see cref="MemoryExtensions.EnumerateLines(ReadOnlySpan{char})"/> splits at.
    /// </summary>
    public static bool TryReadLine(scoped ref ReadOnlySpan<char> text, out ReadOnlySpan<char> line)
    {
        var end = text.IndexOfAny('\r', '\n');

        if (end < 0)
        {
            line = text;
            text = default;
            return !line.IsEmpty;
        }

        line = text[..end];
        text = text[(end + (text[end..].StartsWith("\r\n", StringComparison.Ordinal) ? 2 : 1))..];
        return true;
    }

    public static bool HasTenFields(ReadOnlySpan<char> row)
    {
        return row.Count('\t') == 9;
    }

    /// <summary>
    /// Checks that no field is empty or added a column or a row to <paramref name="row"/>.
    /// </summary>
    /// <exception cref="FormatException">A field is empty, or contains a tab or a line break.</exception>
    public static void ThrowIfNotOneRow(ReadOnlySpan<char> row)
    {
        if (!HasTenFields(row) || row.ContainsAny('\r', '\n'))
        {
            throw new FormatException("A CoNLL-U field cannot contain a tab or a line break.");
        }

        if (row.Contains("\t\t", StringComparison.Ordinal) || row[^1] == '\t')
        {
            throw new FormatException("A CoNLL-U field cannot be empty.");
        }
    }

    /// <summary>
    /// Returns what <paramref name="value"/> writes in <see cref="ISpanFormattable.TryFormat"/>. The buffer grows until
    /// the text fits.
    /// </summary>
    /// <param name="value">The value to format.</param>
    /// <param name="format">The format for the value.</param>
    /// <param name="charCount">The expected number of characters. A low number costs another attempt in a larger buffer.</param>
    public static string Format<T>(T value, string? format = null, int charCount = 0)
        where T : ISpanFormattable
    {
        var text = new DefaultInterpolatedStringHandler(charCount, 1, CultureInfo.InvariantCulture);
        text.AppendFormatted(value, format);
        return text.ToStringAndClear();
    }

    /// <summary>
    /// Reads items separated by <c>|</c>. Skips empty items and the spaces before an item. The caller says whether
    /// to skip the spaces after an item, because they are part of a <c>MISC</c> value.
    /// </summary>
    public static bool TryReadItems<T>(ReadOnlySpan<char> text, bool trimEnd, out IEnumerable<T> items)
        where T : ISpanParsable<T>
    {
        var results = new List<T>();

        foreach (var range in text.Split('|'))
        {
            var item = trimEnd ? text[range].Trim() : text[range].TrimStart();

            if (item.IsEmpty)
            {
                continue;
            }

            if (!T.TryParse(item, CultureInfo.InvariantCulture, out var value))
            {
                items = [];
                return false;
            }

            results.Add(value);
        }

        items = results;
        return true;
    }
}
