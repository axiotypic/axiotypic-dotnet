// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Limits on one support search. They bound the whole request.</summary>
public sealed record SupportOptions
{
    /// <summary>Default limit on the possible cells, before the search removes any.</summary>
    public const int DefaultMaxCells = 256;

    /// <summary>Default limit on the independent equations that remain after removing the zero margins.</summary>
    public const int DefaultMaxConstraints = 128;

    /// <summary>Default limit on the pivots, including those that find the independent equations.</summary>
    public const int DefaultMaxPivots = 100_000;

    /// <summary>Gets the largest number of possible cells to accept.</summary>
    public int MaxCells { get; init; } = DefaultMaxCells;

    /// <summary>Gets the largest number of independent equations to accept.</summary>
    public int MaxConstraints { get; init; } = DefaultMaxConstraints;

    /// <summary>Gets the largest number of pivots to make.</summary>
    public int MaxPivots { get; init; } = DefaultMaxPivots;

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxCells);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxConstraints);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxPivots);
    }
}
