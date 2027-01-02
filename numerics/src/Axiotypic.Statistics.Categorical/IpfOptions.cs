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
    /// If the errors fall slowly from sweep to sweep, the fitted counts can be much less accurate than the margins.
    /// </remarks>
    public double Tolerance { get; init; } = DefaultTolerance;

    /// <summary>Gets what <see cref="Ipf"/> does if the margins force a possible cell to zero.</summary>
    /// <remarks>
    /// <see cref="MatrixIpf"/> accepts only <see cref="BoundaryHandling.Reject"/>. The search for forced zeros needs margins, and
    /// it cannot use the totals of an arbitrary design.
    /// </remarks>
    public BoundaryHandling BoundaryHandling { get; init; } = BoundaryHandling.Reject;

    /// <summary>Gets the limits on the search for forced zeros, which only <see cref="BoundaryHandling.Extend"/> uses.</summary>
    /// <remarks>The search must also stay within <see cref="MaxWorkspaceBytes"/>.</remarks>
    public SupportOptions Support { get; init; } = new();

    /// <summary>Gets the budget in bytes for the numerical buffers.</summary>
    /// <remarks>
    /// If the possible cells are not every combination of some levels, the fit needs a design matrix to count
    /// parameters and may need an exact check of dependent totals. As in <see cref="SupportOptions.MaxWorkspaceBytes"/>,
    /// the estimate omits extra digits of large integers in that check. For a complete table it includes the digits
    /// needed to subtract large offsets exactly. The error history takes about eight bytes per completed sweep
    /// outside the estimate.
    /// </remarks>
    public long MaxWorkspaceBytes { get; init; } = LogLinearOptions.DefaultMaxWorkspaceBytes;

    internal void Validate()
    {
        ArgumentNullException.ThrowIfNull(Support);
        if (!Enum.IsDefined(BoundaryHandling))
            throw new ArgumentOutOfRangeException(nameof(BoundaryHandling), BoundaryHandling, "Expected a defined policy.");
        Support.Validate();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxSweeps);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxWorkspaceBytes);
        if (Tolerance is not (> 0 and < 1))
            throw new ArgumentOutOfRangeException(nameof(Tolerance), Tolerance, "Expected a tolerance between 0 and 1.");
    }
}
