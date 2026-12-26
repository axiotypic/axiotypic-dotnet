// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.CommandLine;

/// <summary>A result as rows and columns. A tool makes a <see cref="Table{TRow}"/>.</summary>
/// <remarks>All the text that can be read here is ready to show. Its control characters are escaped.</remarks>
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
}

/// <summary>A result as rows and columns, with one row for each item.</summary>
/// <typeparam name="TRow">The type of an item.</typeparam>
/// <seealso cref="ResultWriter{T}.Table"/>
public sealed class Table<TRow> : Table
{
    private readonly IEnumerable<TRow> _items;
    private readonly IReadOnlyList<TableColumn<TRow>> _columns;

    /// <summary>Makes a table.</summary>
    /// <param name="items">
    /// The table keeps a reference to this sequence. The first read of <see cref="Rows"/> formats the items in order
    /// with the current culture and saves the rows for later reads.
    /// </param>
    /// <param name="columns">The columns, from left to right. The table copies the array.</param>
    /// <exception cref="ArgumentException">There are no columns or a column is null.</exception>
    public Table(IEnumerable<TRow> items, params TableColumn<TRow>[] columns)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(columns);
        if (columns.Length is 0)
        {
            throw new ArgumentException("A table needs a column.", nameof(columns));
        }

        if (Array.Exists(columns, column => column is null))
        {
            throw new ArgumentException("A column is missing.", nameof(columns));
        }

        _items = items;
        _columns = [.. columns];
    }

    /// <inheritdoc/>
    public override IReadOnlyList<TableColumn> Columns => _columns;

    /// <inheritdoc/>
    public override IReadOnlyList<IReadOnlyList<string>> Rows => field ??= [.. _items.Select(FormatRow)];

    private IReadOnlyList<string> FormatRow(TRow item) => [.. _columns.Select(column => column.TextOf(item))];
}
