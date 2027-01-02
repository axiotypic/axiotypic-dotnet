// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Fits log means of the form offset + Xβ from the column totals Xᵀn.</summary>
/// <remarks>
/// For indicator columns this is the matrix form of iterative proportional fitting in section 10.5.2 of
/// <see href="https://doi.org/10.1007/978-3-031-69038-9">Christensen (2025)</see>. For other columns a bracketed
/// coordinate solve matches one total at a time. Each step adds a multiple of a design column to the log means.
/// </remarks>
public static class MatrixIpf
{
    /// <summary>Fits the model with the default controls.</summary>
    /// <inheritdoc cref="Fit(SufficientStatistics, IpfOptions, CancellationToken)"/>
    public static MatrixFitResult Fit(SufficientStatistics problem) => Fit(problem, new IpfOptions());

    /// <summary>Cycles through the columns in design order, checking all totals after every complete sweep.</summary>
    /// <param name="problem">The design, totals, optional log offset and optional starting counts.</param>
    /// <param name="options">Limits on the sweeps, scaled error and numerical workspace. The boundary policy must be
    /// <see cref="BoundaryHandling.Reject"/>.</param>
    /// <param name="cancellationToken">A token that can stop the fit.</param>
    /// <remarks>
    /// Each nonzero column and its total are divided by the largest absolute value in the column. The rank counts singular
    /// values above <see cref="DesignRank.DefaultTolerance"/> times the largest. A finite fit requires both small errors and
    /// enough room to correct the remaining errors without making a count zero.
    /// </remarks>
    /// <returns>Positive fitted counts or a failure with the errors of any completed sweeps.</returns>
    /// <exception cref="ArgumentException">The options ask for <see cref="BoundaryHandling.Extend"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An option is outside its range.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the fit.</exception>
    public static MatrixFitResult Fit(SufficientStatistics problem, IpfOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(problem);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        options.Validate();
        if (options.BoundaryHandling != BoundaryHandling.Reject)
        {
            throw new ArgumentException("There is no search for forced zeros of an arbitrary design. Use Ipf if the totals " +
                "are margins of a table.", nameof(options));
        }

        var (rows, columns) = (problem.Design.RowCount, problem.Design.ColumnCount);
        // The scaled transpose, SVD work and thin bases, a two-double copy for checking constraints, and sweep buffers.
        // The input design already holds rows × columns in a single array.
        var bytes = sizeof(double) * ((6L * rows * columns) + (16L * (rows + (long)columns)));
        if (bytes > options.MaxWorkspaceBytes)
            return Failure(MatrixFitError.WorkspaceLimit);

        var cycle = new MatrixCycle(problem);
        for (var column = 0; column < columns; column++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (cycle.Prepare(column) is { } error)
                return Failure(error, column);
        }

        SvdFactorization factors;
        try
        {
            factors = SvdFactorization.Create(cycle.Transpose);
        }
        catch (InvalidOperationException)
        {
            return Failure(MatrixFitError.NumericalFailure);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var rank = factors.GetRank(DesignRank.DefaultTolerance);
        if (cycle.PrepareStart(rank, cancellationToken) is { } conflict)
            return Failure(conflict);

        // For consistent totals and residual r, the minimum change to the counts has length at most
        // ||r||₂ / σ_min. This also bounds the change to any one count. Use every column, including repeats.
        var correction = rank == 0 ? 0 : Math.Sqrt(columns) / factors.SingularValues[rank - 1];
        var history = new List<double>();
        MarginCheck check = default;
        while (true)
        {
            if (cycle.Sweep(cancellationToken) is { } failed)
                return Failure(MatrixFitError.NumericalFailure, failed, history.Count == 0 ? null : Diagnostics());

            check = cycle.Check(cancellationToken);
            history.Add(check.Scaled);
            if (double.IsNaN(check.Scaled) || (double.IsInfinity(check.Scaled) && history.Count == options.MaxSweeps))
                return Failure(MatrixFitError.NumericalFailure, diagnostics: Diagnostics());
            if (check.Scaled <= options.Tolerance && check.Smallest > correction * check.Absolute)
                return new MatrixFitResult.Regular(problem, options, bytes, problem.Method, rank, cycle.Means, Diagnostics());
            if (history.Count == options.MaxSweeps)
                return Failure(MatrixFitError.NotConverged, diagnostics: Diagnostics());
        }

        SweepDiagnostics Diagnostics() => new([.. history], check, correction * check.Absolute);

        MatrixFitResult.Failure Failure(MatrixFitError error, int? column = null, SweepDiagnostics? diagnostics = null) =>
            new(problem, options, bytes, problem.Method, error, column, diagnostics);
    }
}
