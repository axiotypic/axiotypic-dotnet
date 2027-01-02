// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Content;

/// <summary>A table. A writer shows every row and column that it holds, unless the table says otherwise.</summary>
/// <remarks>
/// To add a title or notes to a table from <see cref="Create"/>, copy it:
/// <c>new TableBlock(TableBlock.Create(...)) { Title = "Doses" }</c>. In F#, write
/// <c>TableBlock(TableBlock.Create(...), Title = "Doses")</c>.
/// </remarks>
public sealed class TableBlock : Block
{
    /// <param name="columns">The headings, from left to right. The table copies them.</param>
    /// <param name="rows">The rows, each with one cell for each column. The table copies them.</param>
    /// <exception cref="ArgumentException">
    /// There is no column, a heading, row or cell is null, or a row has too few or too many cells.
    /// </exception>
    public TableBlock(IEnumerable<TableHeading> columns, IEnumerable<IEnumerable<RichText>> rows)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(rows);
        Columns = [.. columns.Select(column => column ?? throw new ArgumentException("A heading is missing.", nameof(columns)))];
        if (Columns.IsEmpty)
        {
            throw new ArgumentException("A table needs a column.", nameof(columns));
        }

        Rows = [.. rows.Select(row => Cells(row, Columns.Length))];

        static ImmutableArray<RichText> Cells(IEnumerable<RichText>? row, int count)
        {
            ImmutableArray<RichText> cells =
                [.. row?.Select(cell => cell ?? throw new ArgumentException("A cell is missing.", nameof(rows)))
                    ?? throw new ArgumentException("A row is missing.", nameof(rows))];
            return cells.Length == count ? cells
                : throw new ArgumentException($"A row has {cells.Length} cells, and the table has {count} columns.", nameof(rows));
        }
    }

    /// <summary>Copies a table, so that its other properties can be set.</summary>
    /// <param name="table">The table to copy, with all its properties.</param>
    public TableBlock(TableBlock table)
    {
        ArgumentNullException.ThrowIfNull(table);
        (Columns, Rows) = (table.Columns, table.Rows);
        (Title, EmptyText, Notes) = (table.Title, table.EmptyText, table.Notes);
        (RoundedDigits, OmittedRows, CanDropColumns) = (table.RoundedDigits, table.OmittedRows, table.CanDropColumns);

        // This comes last, because RoundedDigits clears it.
        RoundedColumns = table.RoundedColumns;
    }

    /// <summary>The headings, from left to right.</summary>
    public ImmutableArray<TableHeading> Columns { get; }

    /// <summary>The rows. Each has one cell for each column.</summary>
    public ImmutableArray<ImmutableArray<RichText>> Rows { get; }

    /// <summary>A title, or <see langword="null"/> for none.</summary>
    public RichText? Title { get; init; }

    /// <summary>
    /// What to show in place of the columns when there are no rows. If it is <see langword="null"/>, the headings are shown.
    /// </summary>
    public RichText? EmptyText { get; init; }

    /// <summary>Lines below the table.</summary>
    /// <exception cref="ArgumentException">A note is null.</exception>
    public ImmutableArray<RichText> Notes
    {
        get;
        init => field = value.IsDefault || value.Contains(null!) ? throw new ArgumentException("A note is missing.", nameof(value)) : value;
    } = [];

    /// <summary>
    /// How many significant digits some of the numbers were rounded to, or <see langword="null"/> if none lost a digit. The
    /// writer adds a note below the table. <see cref="Create"/> sets this.
    /// </summary>
    /// <remarks>
    /// After <see cref="Create"/>, the note appears only if a column that the writer shows lost digits. A copy of the table keeps
    /// this. If you set the number yourself, the note always appears.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The number is less than 1.</exception>
    public int? RoundedDigits
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value ?? 1, 1, nameof(value));
            field = value;
            // The digits can be lost in a place that only the caller knows, so no column decides about the note.
            RoundedColumns = default;
        }
    }

    /// <summary>
    /// Whether each column has a number that lost digits. It is the default if the caller set <see cref="RoundedDigits"/>, which
    /// clears it, so set this one afterwards.
    /// </summary>
    internal ImmutableArray<bool> RoundedColumns { get; init; }

    /// <summary>The rows that the table leaves out, or <see langword="null"/> if it holds them all.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Their place is after the last row.</exception>
    public OmittedRows? OmittedRows
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value?.Index ?? 0, Rows.Length, nameof(value));
            field = value;
        }
    }

    /// <summary>The same as <see cref="TableBlock.OmittedRows"/>, which replaces it.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The place of the rows is after the last row.</exception>
    [Obsolete("Use OmittedRows instead, with the same value.")]
    public OmittedRows? Omitted { get => OmittedRows; init => OmittedRows = value; }

    /// <summary>
    /// Whether a writer can leave out columns from the middle, because there are more than <see cref="ContentOptions.MaxColumns"/>
    /// or because a terminal is too narrow. It then says how many. The default is <see langword="false"/>.
    /// </summary>
    public bool CanDropColumns { get; init; }

    /// <summary>Whether the note about rounding belongs below a table that keeps this many columns from each end.</summary>
    internal bool SaysRounded(int first, int last) =>
        RoundedDigits is not null
        && (RoundedColumns.IsDefault || RoundedColumns.AsSpan()[..first].Contains(true) || RoundedColumns.AsSpan()[^last..].Contains(true));

    /// <summary>Makes a table with a row for each item. It never leaves out a row.</summary>
    /// <typeparam name="TRow">What each row comes from.</typeparam>
    /// <param name="options">The culture, the formatters and the number of digits.</param>
    /// <param name="rows">The items, which are read once.</param>
    /// <param name="columns">The columns, from left to right.</param>
    /// <returns>The table.</returns>
    /// <exception cref="ArgumentException">
    /// There is no column, a column is null, or the content of a value does not fit on one line of a paragraph.
    /// </exception>
    public static TableBlock Create<TRow>(ContentOptions options, IEnumerable<TRow> rows, params ContentColumn<TRow>[] columns)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(columns);
        if (columns.Length is 0 || Array.IndexOf(columns, null) >= 0)
        {
            throw new ArgumentException(columns.Length is 0 ? "A table needs a column." : "A column is missing.", nameof(columns));
        }

        object?[][] values = [.. rows.Select(row => columns.Select(column => column.ValueSelector(row)).ToArray())];
        var headings = new TableHeading[columns.Length];
        var cells = new RichText[values.Length][];
        for (var row = 0; row < cells.Length; row++)
        {
            cells[row] = new RichText[columns.Length];
        }

        var isRounded = new bool[columns.Length];
        for (var column = 0; column < columns.Length; column++)
        {
            var isNumeric = false;
            var hasText = false;
            var hasTime = false;
            foreach (var row in values)
            {
                if (row[column] is { } value)
                {
                    var isNumber = ValueText.IsNumber(value);
                    isNumeric |= isNumber;
                    hasText |= !isNumber;
                    hasTime |= value is DateTime { TimeOfDay.Ticks: > 0 };
                }
            }

            headings[column] = new TableHeading(
                columns[column].Heading,
                columns[column].Alignment ?? (isNumeric && !hasText ? CellAlignment.End : CellAlignment.Start));
            for (var row = 0; row < cells.Length; row++)
            {
                cells[row][column] = options.Cell(values[row][column], columns[column].Format, hasTime, nameof(columns), out var lostDigits);
                isRounded[column] |= lostDigits;
            }
        }

        return new TableBlock(headings, cells)
        {
            RoundedDigits = isRounded.Contains(true) ? options.MaxDigits : null,
            RoundedColumns = [.. isRounded],
        };
    }
}
