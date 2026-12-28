// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.CommandLine;

/// <summary>A result as rows and columns. A tool makes a <see cref="Table{TRow}"/>.</summary>
/// <remarks>
/// All the text that can be read here is ready to show. Its control characters are escaped. A number or a date in a cell keeps
/// the direction marks that its culture gives it.
/// </remarks>
public abstract class Table
{
    private protected Table()
    {
    }

    /// <summary>A line before the rows, or <see langword="null"/> for none.</summary>
    public string? Title { get; init => field = value is null ? null : DisplayText.Escape(value); }

    /// <summary>Lines after the rows. The table copies them when set.</summary>
    /// <exception cref="ArgumentException">A note is null.</exception>
    public IReadOnlyList<string> Notes
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = [.. value.Select(note => DisplayText.Escape(note ?? throw new ArgumentException("A note is missing.", nameof(value))))];
        }
    } = [];

    /// <summary>
    /// What to show in place of the columns when there are no rows. If it is <see langword="null"/>, the headings are shown.
    /// </summary>
    public string? EmptyMessage { get; init => field = value is null ? null : DisplayText.Escape(value); }

    /// <summary>The columns, from left to right.</summary>
    public abstract IReadOnlyList<TableColumn> Columns { get; }

    /// <summary>The rows. Each has one value for each column.</summary>
    public abstract IReadOnlyList<IReadOnlyList<string>> Rows { get; }

    // Only the columns of a command-line table wrap. Its title, empty message and notes each keep their own line.
    internal void WriteTo(TextWriter output, int? width)
    {
        if (Title is { } title)
        {
            output.WriteLine(title);
            output.WriteLine();
        }

        if (Rows.Count is 0 && EmptyMessage is { } message)
        {
            output.WriteLine(message);
        }
        else
        {
            var table = new TextTable
            {
                Headings = [.. Columns.Select(column => new StyledText(column.Heading))],
                AlignsEnd = [.. Columns.Select(column => column.Alignment is TableAlignment.Right)],
                Rows = [.. Rows.Select(row => row.Select(value => new StyledText(value)).ToArray())],
            };
            TableText.Write(table, output, width);
        }

        if (Notes.Count > 0)
        {
            output.WriteLine();
        }

        foreach (var note in Notes)
        {
            output.WriteLine(note);
        }
    }
}
