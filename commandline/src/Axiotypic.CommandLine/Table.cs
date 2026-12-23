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

    /// <summary>Lines after the rows.</summary>
    public IReadOnlyList<string> Notes
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = [.. value.Select(DisplayText.Escape)];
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
    private readonly TableColumn<TRow>[] _columns;

    /// <summary>Makes a table.</summary>
    /// <param name="items">The items, in the order of the rows.</param>
    /// <param name="columns">The columns, from left to right.</param>
    /// <exception cref="ArgumentException">There is no column.</exception>
    public Table(IEnumerable<TRow> items, params TableColumn<TRow>[] columns)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(columns);
        if (columns.Length is 0)
        {
            throw new ArgumentException("A table needs a column.", nameof(columns));
        }

        _items = items;
        _columns = [.. columns];
    }

    /// <inheritdoc/>
    public override IReadOnlyList<TableColumn> Columns => _columns;

    /// <inheritdoc/>
    public override IReadOnlyList<IReadOnlyList<string>> Rows => field ??= [.. _items.Select(item => _columns.Select(column => column.TextOf(item)).ToArray())];
}
