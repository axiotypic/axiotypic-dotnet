// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Controls for a map of a two-way table.</summary>
public sealed record MapOptions
{
    /// <summary>The rank tolerance that applies unless the caller supplies one.</summary>
    public const double DefaultRankTolerance = 1e-13;

    /// <summary>Gets the largest number of dimensions to keep, or null to keep them all.</summary>
    /// <remarks>
    /// A map has at most as many dimensions as its rank. If two singular values are equal, only the plane of their two
    /// dimensions has a meaning, so keep both or neither.
    /// </remarks>
    public int? MaxDimensions { get; init; }

    /// <summary>Gets whether to leave out rows and columns with no counts. The default refuses such a table.</summary>
    /// <remarks>An empty row or column has no profile. If it is left out, it keeps its position in the results, with
    /// undefined (NaN) coordinates.</remarks>
    public bool OmitEmptyLevels { get; init; }

    /// <summary>Gets the share of the largest singular value at or below which another one counts as zero.</summary>
    public double RankTolerance { get; init; } = DefaultRankTolerance;

    internal void Validate()
    {
        if (MaxDimensions is int dimensions)
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dimensions, nameof(MaxDimensions));
        if (RankTolerance is not (> 0 and < 1))
            throw new ArgumentOutOfRangeException(nameof(RankTolerance));
    }
}
