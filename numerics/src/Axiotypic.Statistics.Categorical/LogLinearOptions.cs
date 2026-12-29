// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Controls for a regular log-linear fit.</summary>
public sealed record LogLinearOptions
{
    /// <summary>Default budget for the estimated simultaneous numerical buffers, in bytes.</summary>
    public const long DefaultMaxWorkspaceBytes = 256L * 1024 * 1024;

    /// <summary>Gets the controls passed to the recorded Poisson solver.</summary>
    /// <remarks>With no additional rank check the table basis still uses <see cref="DesignRank.DefaultTolerance"/>.</remarks>
    public CountFitOptions Counts { get; init; } = new();

    /// <summary>Gets the coding of the candidates before numerical basis selection.</summary>
    public CodingOptions Coding { get; init; } = CodingOptions.Treatment;

    /// <summary>Gets the budget in bytes, including candidate columns before alias removal.</summary>
    public long MaxWorkspaceBytes { get; init; } = DefaultMaxWorkspaceBytes;

    internal void Validate()
    {
        ArgumentNullException.ThrowIfNull(Counts);
        ArgumentNullException.ThrowIfNull(Coding);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxWorkspaceBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Counts.MaxIterations, nameof(Counts.MaxIterations));
        if (Counts.Tolerance is not (> 0 and < 1))
            throw new ArgumentOutOfRangeException(nameof(Counts.Tolerance));
        if (Counts.RankTolerance is not (null or (> 0 and < 1)))
            throw new ArgumentOutOfRangeException(nameof(Counts.RankTolerance));
    }
}
