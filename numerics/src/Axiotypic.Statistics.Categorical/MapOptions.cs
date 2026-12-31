// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Controls for a map of a two-way table, or of several factors.</summary>
public sealed record MapOptions
{
    /// <summary>The rank tolerance that applies unless the caller supplies one.</summary>
    public const double DefaultRankTolerance = 1e-13;

    /// <summary>The limit on the estimated size of the arrays that applies unless the caller supplies one, 256 MiB.</summary>
    public const long DefaultMaxWorkspaceBytes = 256L * 1024 * 1024;

    /// <summary>Gets the largest number of dimensions to keep, or null for as many as the rank.</summary>
    /// <remarks>
    /// A map has at most as many dimensions as its rank. If two singular values are equal, only the plane of their two
    /// dimensions has a meaning, so keep both or neither.
    /// </remarks>
    public int? MaxDimensions { get; init; }

    /// <summary>Gets whether to leave out rows and columns with no counts. The default refuses such a table.</summary>
    /// <remarks>An empty row, column or level has no profile. If omitted, it keeps its position in the results, with
    /// undefined (NaN) coordinates.</remarks>
    public bool OmitEmptyLevels { get; init; }

    /// <summary>Gets the largest estimated size, in bytes, of the arrays for the work and the result.</summary>
    /// <remarks>
    /// All maps check the budget before allocating residuals. For a two-way table the map also checks before allocating
    /// the margins, using a lower bound if it can omit empty levels. The estimate includes arrays from different phases.
    /// A smaller <see cref="MaxDimensions"/> can lower it.
    /// </remarks>
    public long MaxWorkspaceBytes { get; init; } = DefaultMaxWorkspaceBytes;

    /// <summary>Gets the share of the largest singular value at or below which another one counts as zero.</summary>
    public double RankTolerance { get; init; } = DefaultRankTolerance;

    internal void Validate()
    {
        if (MaxDimensions is int dimensions)
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dimensions, nameof(MaxDimensions));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxWorkspaceBytes);
        if (RankTolerance is not (> 0 and < 1))
            throw new ArgumentOutOfRangeException(nameof(RankTolerance));
    }
}
