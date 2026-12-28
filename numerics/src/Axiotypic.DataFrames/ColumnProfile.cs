// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>Counts from one scan of a column. The description shares the series' category set.</summary>
public sealed class ColumnProfile
{
    internal ColumnProfile(ColumnDescription column, int missingCount, int distinctCount) =>
        (Column, MissingCount, DistinctCount) = (column, missingCount, distinctCount);

    /// <summary>Gets the position, name, type and category metadata of this column.</summary>
    public ColumnDescription Column { get; }

    /// <summary>Gets the number of null, NA or NaN entries.</summary>
    public int MissingCount { get; }

    /// <summary>Gets the number of recorded entries, including zeros.</summary>
    public int PresentCount => Column.Length - MissingCount;

    /// <summary>Gets the number of distinct present values under the column's equality rules.</summary>
    public int DistinctCount { get; }
}
