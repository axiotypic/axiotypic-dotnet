// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Controls for a fit from margins or design column totals.</summary>
public sealed record IpfOptions
{
    /// <summary>The default limit on complete sweeps.</summary>
    public const int DefaultMaxSweeps = 10_000;

    /// <summary>The default for the largest scaled margin error.</summary>
    public const double DefaultTolerance = 1e-12;

    /// <summary>Gets the number of sweeps after which the fit gives up. A sweep uses every margin once.</summary>
    public int MaxSweeps { get; init; } = DefaultMaxSweeps;

    /// <summary>Gets the largest acceptable difference between a fitted and a given total, divided by the larger of one and the
    /// absolute value of the given total. <see cref="MatrixIpf"/> first divides each nonzero column and its total by the
    /// largest absolute entry of the column.</summary>
    /// <remarks>
    /// Each sweep removes a share of the error that is left. If that share is small, the fitted counts can be much less accurate
    /// than the margins. The default is small for that reason.
    /// </remarks>
    public double Tolerance { get; init; } = DefaultTolerance;

    /// <summary>Gets what <see cref="Ipf"/> does if the margins force a possible cell to zero.</summary>
    /// <remarks>
    /// <see cref="MatrixIpf"/> accepts only <see cref="BoundaryPolicy.Reject"/>. The search for forced zeros needs margins, and
    /// it cannot use the totals of an arbitrary design.
    /// </remarks>
    public BoundaryPolicy Boundary { get; init; } = BoundaryPolicy.Reject;

    /// <summary>Gets the limits on the search for forced zeros, which only <see cref="BoundaryPolicy.Extend"/> uses.</summary>
    /// <remarks>The search must also stay within <see cref="MaxWorkspaceBytes"/>.</remarks>
    public SupportOptions Support { get; init; } = new();

    /// <summary>Gets the budget in bytes for the numerical buffers.</summary>
    /// <remarks>
    /// A table also needs a design matrix to count its parameters, unless its possible cells are every combination of some
    /// levels. The error history is not in the estimate. It takes about eight bytes for each completed sweep.
    /// </remarks>
    public long MaxWorkspaceBytes { get; init; } = LogLinearOptions.DefaultMaxWorkspaceBytes;

    internal void Validate()
    {
        ArgumentNullException.ThrowIfNull(Support);
        if (!Enum.IsDefined(Boundary))
            throw new ArgumentOutOfRangeException(nameof(Boundary), Boundary, "Expected a defined policy.");
        Support.Validate();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxSweeps);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxWorkspaceBytes);
        if (Tolerance is not (> 0 and < 1))
            throw new ArgumentOutOfRangeException(nameof(Tolerance), Tolerance, "Expected a tolerance between 0 and 1.");
    }
}
