// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Language.Annotations;

internal static class ConlluText
{
    /// <summary>
    /// Takes the next line from <paramref name="text"/>. Splits only at CR, LF and CRLF, because a field can
    /// contain the other line breaks that <see cref="MemoryExtensions.EnumerateLines(ReadOnlySpan{char})"/> splits at.
    /// </summary>
    public static bool TryReadLine(ref ReadOnlySpan<char> text, out ReadOnlySpan<char> line)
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

    /// <summary>
    /// Checks that no field is empty or added a column or a row to <paramref name="row"/>.
    /// </summary>
    /// <exception cref="FormatException">A field is empty, or contains a tab or a line break.</exception>
    public static void ThrowIfNotOneRow(ReadOnlySpan<char> row)
    {
        if (row.Count('\t') != 9 || row.ContainsAny('\r', '\n'))
        {
            throw new FormatException("A CoNLL-U field cannot contain a tab or a line break.");
        }

        if (row.Contains("\t\t", StringComparison.Ordinal) || row[^1] == '\t')
        {
            throw new FormatException("A CoNLL-U field cannot be empty.");
        }
    }

    /// <summary>
    /// Writes <paramref name="items"/> separated by <c>|</c>.
    /// </summary>
    public static bool TryWriteItems<T>(Span<char> destination, IReadOnlyList<T> items, out int charsWritten)
        where T : ISpanFormattable
    {
        charsWritten = 0;

        for (var i = 0; i < items.Count; i++)
        {
            if (i > 0)
            {
                if (destination.Length <= charsWritten)
                {
                    charsWritten = 0;
                    return false;
                }

                destination[charsWritten++] = '|';
            }

            if (!items[i].TryFormat(destination[charsWritten..], out var itemChars, default, CultureInfo.InvariantCulture))
            {
                charsWritten = 0;
                return false;
            }

            charsWritten += itemChars;
        }

        return true;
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

    /// <summary>
    /// Gets the number of characters in <paramref name="value"/> when it is written as CoNLL-U.
    /// </summary>
    public static int GetCharCount(int value)
    {
        Span<char> buffer = stackalloc char[11];
        _ = value.TryFormat(buffer, out var charsWritten, default, CultureInfo.InvariantCulture);
        return charsWritten;
    }
}
