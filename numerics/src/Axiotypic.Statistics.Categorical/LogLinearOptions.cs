// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Controls for a log-linear fit.</summary>
public sealed record LogLinearOptions
{
    /// <summary>Default budget for the estimated simultaneous numerical buffers, in bytes.</summary>
    public const long DefaultMaxWorkspaceBytes = 256L * 1024 * 1024;

    /// <summary>Gets the controls passed to the recorded Poisson solver.</summary>
    /// <remarks>With no additional rank check the table basis still uses <see cref="DesignRank.DefaultTolerance"/>.</remarks>
    public CountFitOptions Counts { get; init; } = new();

    /// <summary>Gets the coding of the candidates before numerical basis selection.</summary>
    public CodingOptions Coding { get; init; } = CodingOptions.Treatment;

    /// <summary>Gets what to do if the largest likelihood needs a fitted count of zero in a possible cell.</summary>
    public BoundaryPolicy Boundary { get; init; } = BoundaryPolicy.Reject;

    /// <summary>Gets the limits on the search for forced zeros, which only <see cref="BoundaryPolicy.Extend"/> uses.</summary>
    /// <remarks>The search must also stay within <see cref="MaxWorkspaceBytes"/>.</remarks>
    public SupportOptions Support { get; init; } = new();

    /// <summary>Gets the budget in bytes, including candidate columns before alias removal.</summary>
    /// <remarks>If some cells are forced to zero, the design of the full model and the fit to the other cells share it.</remarks>
    public long MaxWorkspaceBytes { get; init; } = DefaultMaxWorkspaceBytes;

    internal void Validate()
    {
        ArgumentNullException.ThrowIfNull(Counts);
        ArgumentNullException.ThrowIfNull(Coding);
        ArgumentNullException.ThrowIfNull(Support);
        if (!Enum.IsDefined(Boundary))
            throw new ArgumentOutOfRangeException(nameof(Boundary), Boundary, "Expected a defined policy.");
        Support.Validate();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxWorkspaceBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Counts.MaxIterations, nameof(Counts.MaxIterations));
        if (Counts.Tolerance is not (> 0 and < 1))
            throw new ArgumentOutOfRangeException(nameof(Counts.Tolerance));
        if (Counts.RankTolerance is not (null or (> 0 and < 1)))
            throw new ArgumentOutOfRangeException(nameof(Counts.RankTolerance));
    }
}
