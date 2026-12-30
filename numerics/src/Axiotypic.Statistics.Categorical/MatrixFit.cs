// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>The outcome of matching sufficient statistics. These totals alone give no residual deviance.</summary>
public sealed class MatrixFit
{
    private readonly double[] _means;

    internal MatrixFit(bool coordinate, long? bytes, MarginFitError? error, double[] means, int sweeps, double residual) =>
        (UsedCoordinateSolve, EstimatedWorkspaceBytes, Error, _means, Sweeps, MaximumScaledError) =
            (coordinate, bytes, error, means, sweeps, residual);

    /// <summary>Gets whether the method solved a scalar equation for each column.</summary>
    public bool UsedCoordinateSolve { get; }

    /// <summary>Gets the estimated buffer size, or null if an array would be too large.</summary>
    public long? EstimatedWorkspaceBytes { get; }

    /// <summary>Gets the reason for failure, or null on success.</summary>
    public MarginFitError? Error { get; }

    /// <summary>Gets the positive means in design order, empty on failure.</summary>
    public ReadOnlySpan<double> FittedCounts => _means;

    /// <summary>Gets the number of complete passes.</summary>
    public int Sweeps { get; }

    /// <summary>Gets the largest absolute score divided by the larger of one and the absolute target, after
    /// scaling each column to maximum magnitude one. NaN before the first pass.</summary>
    public double MaximumScaledError { get; }
}
