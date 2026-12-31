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

    /// <summary>Default budget for the estimated storage of the search, in bytes.</summary>
    public const long DefaultMaxWorkspaceBytes = 256L * 1024 * 1024;

    /// <summary>Gets the largest number of possible cells to accept.</summary>
    public int MaxCells { get; init; } = DefaultMaxCells;

    /// <summary>Gets the largest number of independent equations to accept.</summary>
    public int MaxConstraints { get; init; } = DefaultMaxConstraints;

    /// <summary>Gets the largest number of pivots to make.</summary>
    public int MaxPivots { get; init; } = DefaultMaxPivots;

    /// <summary>Gets the budget in bytes for the equations, the search and the proof.</summary>
    /// <remarks>
    /// The search estimates them before it stores any equation. The estimate leaves out the digits of numbers that do not
    /// fit in the structure of a <see cref="System.Numerics.BigInteger"/>. It grows with the possible cells, with the
    /// number of margins that have different axes, and with the cells of the full table, including impossible ones.
    /// </remarks>
    public long MaxWorkspaceBytes { get; init; } = DefaultMaxWorkspaceBytes;

    /// <summary>Gets the same limits, with a budget of at most the given number of bytes.</summary>
    internal SupportOptions Within(long bytes) => this with { MaxWorkspaceBytes = Math.Min(MaxWorkspaceBytes, bytes) };

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxCells);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxConstraints);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxPivots);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxWorkspaceBytes);
    }
}
