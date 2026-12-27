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
