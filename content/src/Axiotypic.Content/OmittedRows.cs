// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>Rows that a <see cref="TableBlock"/> leaves out. The writer says how many, at the place where they belong.</summary>
/// <param name="Index">How many of the table's rows come before them.</param>
/// <param name="Count">How many rows are left out. It is at least 1.</param>
/// <exception cref="ArgumentOutOfRangeException">The index is negative, or the count is less than 1.</exception>
public sealed record OmittedRows(int Index, long Count)
{
    /// <summary>How many of the table's rows come before them.</summary>
    public int Index
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    } = Index >= 0 ? Index : throw new ArgumentOutOfRangeException(nameof(Index));

    /// <summary>How many rows are left out.</summary>
    public long Count
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            field = value;
        }
    } = Count >= 1 ? Count : throw new ArgumentOutOfRangeException(nameof(Count));
}
