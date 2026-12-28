// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.Content;

namespace Axiotypic.CommandLine;

/// <summary>A table with its text as an output that is not Unicode shows it, so that its columns still line up there.</summary>
internal sealed class EncodedTable : Table
{
    private EncodedTable(Table table, Encoding encoding)
    {
        Title = table.Title is { } title ? DisplayText.In(encoding, title) : null;
        EmptyMessage = table.EmptyMessage is { } message ? DisplayText.In(encoding, message) : null;
        Notes = [.. table.Notes.Select(note => DisplayText.In(encoding, note))];
        Columns = [.. table.Columns.Select(column => new Column(DisplayText.In(encoding, column.Heading)) { Alignment = column.Alignment })];
        Rows = [.. table.Rows.Select(EncodeRow)];

        // The values are escaped already, so a direction mark that is left comes from a number or a date.
        IReadOnlyList<string> EncodeRow(IReadOnlyList<string> row) => [.. row.Select(value => DisplayText.Of(TextRun.Formatted(value), encoding))];
    }

    public override IReadOnlyList<TableColumn> Columns { get; }

    public override IReadOnlyList<IReadOnlyList<string>> Rows { get; }

    /// <summary>The table itself, if the encoding has every character.</summary>
    public static Table Of(Table table, Encoding encoding) =>
        DisplayText.HasEveryCharacter(encoding) ? table : new EncodedTable(table, encoding);

    private sealed class Column(string heading) : TableColumn(heading);
}
