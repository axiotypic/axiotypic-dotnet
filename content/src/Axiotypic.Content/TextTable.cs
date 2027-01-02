// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>A table whose text is ready to show: its characters are escaped, and the output has each of them.</summary>
internal sealed record TextTable
{
    public StyledText? Title { get; init; }

    public required StyledText[] Headings { get; init; }

    /// <summary>For each column, whether its text goes to the end of the cell.</summary>
    public required bool[] AlignsEnd { get; init; }

    public required StyledText[][] Rows { get; init; }

    /// <summary>A line that stands for rows that are left out, and how many rows come before it.</summary>
    public (int Index, StyledText Text)? Omitted { get; init; }

    public StyledText[] Notes { get; init; } = [];

    /// <summary>
    /// Makes the note about rounding for a table that keeps so many columns from the start and so many from the end. It gives
    /// <see langword="null"/> if none of those lost digits.
    /// </summary>
    public Func<int, int, StyledText?>? RoundedNote { get; init; }

    /// <summary>What to show in place of the columns when there are no rows.</summary>
    public StyledText? EmptyMessage { get; init; }

    /// <summary>
    /// Makes the note that says how many columns are left out, of how many, and whether the width is why. If it is
    /// <see langword="null"/>, the table keeps every column.
    /// </summary>
    public Func<int, int, bool, StyledText>? DroppedColumns { get; init; }

    /// <summary>How many columns were left out of the middle before the table came here.</summary>
    public int MissingColumns { get; init; }

    /// <summary>The most columns to show, if the table can leave out any.</summary>
    public int MostColumns { get; init; } = int.MaxValue;
}
