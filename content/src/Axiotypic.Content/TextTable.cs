// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>A table whose text is ready to show: its characters are escaped, and the output has each of them.</summary>
internal sealed class TextTable
{
    public string? Title { get; init; }

    public required string[] Headings { get; init; }

    /// <summary>For each column, whether its text goes to the end of the cell.</summary>
    public required bool[] AlignsEnd { get; init; }

    public required string[][] Rows { get; init; }

    /// <summary>A line that stands for rows that are left out, and how many rows come before it.</summary>
    public (int Index, string Text)? Omitted { get; init; }

    public string[] Notes { get; init; } = [];

    /// <summary>What to show in place of the columns when there are no rows.</summary>
    public string? EmptyMessage { get; init; }
}
