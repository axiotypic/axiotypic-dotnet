// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Content;

/// <summary>Applies the limit on columns for a writer whose output has no width. <see cref="TableText"/> does so for text.</summary>
internal static class TableLimit
{
    /// <summary>What stands in place of the columns that are left out. ASCII shows in every encoding.</summary>
    public const string Mark = "...";

    /// <summary>Leaves out columns from the middle if there are too many. It always keeps the first.</summary>
    /// <returns>The table to show, and every note that belongs below it.</returns>
    public static (TableBlock Table, ImmutableArray<RichText> Notes) Apply(TableBlock table, ContentOptions options)
    {
        var total = table.Columns.Length + table.MissingColumns;
        var showsColumns = table.Rows.Length > 0 || table.Omitted is { } || table.EmptyText is null;
        if (!table.CanDropColumns || !showsColumns || options.MaxColumns is not { } most || total <= most)
        {
            return (table, Notes(table.Columns.Length, 0));
        }

        var last = most / 2;
        var first = most - last;
        return (
            new TableBlock(Keep(table.Columns, new TableHeading(Mark)), table.Rows.Select(row => Keep<RichText>(row, Mark)))
            {
                Title = table.Title,
                Omitted = table.Omitted,
            },
            Notes(first, last).Add(TableNotes.Dropped(total - most, total, isTooWide: false, options)));

        // Digits that were lost in a column that is left out are no concern of the reader.
        ImmutableArray<RichText> Notes(int first, int last) =>
            table.SaysRounded(first, last) && table.RoundedDigits is { } digits ? table.Notes.Add(TableNotes.Rounded(digits, options)) : table.Notes;

        IEnumerable<T> Keep<T>(ImmutableArray<T> values, T mark) => [.. values[..first], mark, .. values[^last..]];
    }
}
