// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Limits on one search through the tables that share some totals.</summary>
public sealed record EnumerationBudget
{
    /// <summary>The limit on visited states that applies unless the caller supplies one.</summary>
    public const long DefaultMaxStates = 1_000_000;

    /// <summary>The limit on the estimated storage that applies unless the caller supplies one, 256 MiB.</summary>
    public const long DefaultMaxWorkspaceBytes = 256L * 1024 * 1024;

    /// <summary>Gets the largest number of states to visit.</summary>
    /// <remarks>
    /// The search fills one cell at a time. Its start is one state, and so is each value that it tries in a cell, whether
    /// or not that value leads to a table. A cell with only one value left costs nothing. So a search needs at least one
    /// state for each table.
    /// </remarks>
    public long MaxStates { get; init; } = DefaultMaxStates;

    /// <summary>Gets the largest estimated size, in bytes, of what the search holds at once.</summary>
    /// <remarks>
    /// This covers the equations, the search and what it keeps for each table or group. <see cref="ExactConditional.Test"/>
    /// keeps no tables, so only the first two count there. The estimate leaves out the overhead of the runtime.
    /// </remarks>
    public long MaxWorkspaceBytes { get; init; } = DefaultMaxWorkspaceBytes;

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxStates);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxWorkspaceBytes);
    }
}
