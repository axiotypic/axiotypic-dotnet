// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Axiotypic.Collections.Generic;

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

    public static bool IsEmptyNode(ReadOnlySpan<char> row, int? afterWord = null)
    {
        var id = new ConlluRowReader(row).Next;
        return id.Contains('.')
            && HasTenFields(row)
            && TokenIndex.TryParse(id, CultureInfo.InvariantCulture, out var index)
            && index.IsEmptyNode
            && (afterWord is null || index.Start == afterWord);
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
    /// Returns the items as a string, with <c>|</c> between them.
    /// </summary>
    public static string JoinItems<T>(IEnumerable<T> items, [CallerArgumentExpression(nameof(items))] string? paramName = null)
        where T : ISpanFormattable
    {
        var text = new DefaultInterpolatedStringHandler(0, 0, CultureInfo.InvariantCulture);
        var isFirst = true;

        foreach (var item in items)
        {
            NonNullItems.ThrowIfNull(item, paramName);

            if (!isFirst)
            {
                text.AppendLiteral("|");
            }

            text.AppendFormatted(item);
            isFirst = false;
        }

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
        var success = TryFillItems(text, trimEnd, results);
        items = success ? results : [];
        return success;
    }

    // Only fill a list that the caller can discard on failure.
    public static bool TryFillItems<T>(ReadOnlySpan<char> text, bool trimEnd, List<T> results)
        where T : ISpanParsable<T>
    {
        while (TryReadItem(ref text, trimEnd, out var item))
        {
            if (!T.TryParse(item, CultureInfo.InvariantCulture, out var value))
            {
                return false;
            }

            results.Add(value);
        }

        return true;
    }

    /// <summary>
    /// Reads items as <see cref="TryReadItems{T}"/> does, into a new collection. Returns <see langword="false"/> if two
    /// items have the same key.
    /// </summary>
    public static bool TryReadKeyedItems<TCollection, TKey, T>(
        ReadOnlySpan<char> text, bool trimEnd, Func<T, TKey> getKey, Func<IEnumerable<T>, TCollection> create,
        [MaybeNullWhen(false)] out TCollection result)
        where TCollection : ReadOnlyKeyedValueCollection<TKey, T>
        where TKey : notnull
        where T : ISpanParsable<T>
    {
        // The values go to the new collection in the order of the text.
        var items = new OrderedDictionary<TKey, T>();

        while (TryReadItem(ref text, trimEnd, out var item))
        {
            if (!T.TryParse(item, CultureInfo.InvariantCulture, out var value) || !items.TryAdd(getKey(value), value))
            {
                result = null;
                return false;
            }
        }

        result = create(items.Values);
        return true;
    }

    /// <summary>
    /// Takes the next item that is not empty from <paramref name="text"/>.
    /// </summary>
    private static bool TryReadItem(scoped ref ReadOnlySpan<char> text, bool trimEnd, out ReadOnlySpan<char> item)
    {
        while (!text.IsEmpty)
        {
            var end = text.IndexOf('|');
            item = end < 0 ? text : text[..end];
            text = end < 0 ? default : text[(end + 1)..];
            item = trimEnd ? item.Trim() : item.TrimStart();

            if (!item.IsEmpty)
            {
                return true;
            }
        }

        item = default;
        return false;
    }
}
