// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Fit controls, search limits and stepwise decision rules.</summary>
public sealed record SelectionOptions
{
    /// <summary>Gets the limit on candidate visits including the start, rejected moves and cache hits.</summary>
    public int MaxCandidates { get; init; } = 10_000;

    /// <summary>Gets the limit on the sum of estimated workspaces for cached fits, in bytes.</summary>
    public long MaxCacheBytes { get; init; } = LogLinearOptions.DefaultMaxWorkspaceBytes;

    /// <summary>Gets the controls for each candidate. Nonregular fits cannot enter a comparison.</summary>
    public LogLinearOptions FitOptions { get; init; } = new() { BoundaryHandling = BoundaryHandling.Extend };

    /// <summary>Gets the statistic for comparisons between neighbors.</summary>
    public NestedStatistic Statistic { get; init; }

    /// <summary>Gets the stepwise ranking rule.</summary>
    public SelectionRule Rule { get; init; }

    /// <summary>Gets the reference dispersion estimator for Cₚ.</summary>
    public DispersionEstimator Dispersion { get; init; }

    /// <summary>Gets the largest entry probability.</summary>
    public double Entry { get; init; } = 0.05;

    /// <summary>Gets the probability a removal test must exceed.</summary>
    public double Removal { get; init; } = 0.05;

    internal void Validate()
    {
        ArgumentNullException.ThrowIfNull(FitOptions);
        FitOptions.Validate();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxCandidates);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxCacheBytes);
        if (Entry is not (>= 0 and <= 1))
            throw new ArgumentOutOfRangeException(nameof(Entry));
        if (Removal is not (>= 0 and <= 1))
            throw new ArgumentOutOfRangeException(nameof(Removal));
        if (!Enum.IsDefined(Statistic))
            throw new ArgumentOutOfRangeException(nameof(Statistic));
        if (!Enum.IsDefined(Rule))
            throw new ArgumentOutOfRangeException(nameof(Rule));
        if (!Enum.IsDefined(Dispersion))
            throw new ArgumentOutOfRangeException(nameof(Dispersion));
    }
}
