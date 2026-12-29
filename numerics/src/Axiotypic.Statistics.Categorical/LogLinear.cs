// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Fits a hierarchical table on its active cells with a log link and a Poisson solver.</summary>
public static class LogLinear
{
    /// <summary>Fits the regular model with treatment coding and the default solver and workspace controls.</summary>
    public static TableFitResult Fit(LogLinearSpec spec) => Fit(spec, new LogLinearOptions());

    /// <summary>Fits a regular model. A separating direction is a failure and never requests a boundary estimate.</summary>
    /// <exception cref="OperationCanceledException">The caller canceled the request. No partial result is returned.</exception>
    public static TableFitResult Fit(LogLinearSpec spec, LogLinearOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        options.Validate();

        var bytes = TableWorkspace.Estimate(spec);
        if (bytes is null || bytes > options.MaxWorkspaceBytes)
            return new TableFitResult.Failure(TableFitError.WorkspaceLimit, spec, options, bytes);
        if (spec.Sample.ActiveCells.IsEmpty)
            return new TableFitResult.Failure(TableFitError.EmptySupport, spec, options, bytes);

        foreach (var cell in spec.Sample.ActiveCells)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (spec.Table.Counts[cell] > int.MaxValue)
                return new TableFitResult.Failure(TableFitError.CountOverflow, spec, options, bytes, cell: cell);
        }

        var design = spec.Compile(options.Coding);
        cancellationToken.ThrowIfCancellationRequested();
        var basis = new TableBasis(design, options.Counts.RankTolerance ?? DesignRank.DefaultTolerance, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        // Offsets are already on the log scale, including when constructed from exposures.
        var offset = spec.Offset is null ? null : Offset.Fixed(design.Offsets);
        var model = new RegressionSpec(basis.Matrix, Response.Poisson<long>(design.Counts), Link.Log, offset);
        var recorded = GeneralizedLinearModel.FitPoisson(model, options.Counts, cancellationToken);
        return Complete(basis, options, bytes.Value, recorded.Result, recorded.Record, cancellationToken);
    }

    internal static TableFitResult Complete(TableBasis basis, LogLinearOptions options, long bytes,
        FitResult<PoissonFit> result, FitRecord record, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var spec = basis.Design.Spec;
        if (result.Value is not PoissonFit poisson)
        {
            var error = result.Value switch
            {
                MissingData => TableFitError.MissingData,
                RankDeficient => TableFitError.RankDeficient,
                Separated => TableFitError.Separated,
                NotConverged => TableFitError.NotConverged,
                _ => throw new InvalidOperationException("The Poisson solver returned an empty or unknown result."),
            };
            int? cell = result.Value is MissingData { Observations.Count: > 0 } missing
                ? basis.Design.RowToCell[missing.Observations[0].Row] : null;
            return new TableFitResult.Failure(error, spec, options, bytes, basis, record, result, cell);
        }

        var fixedRank = 0;
        foreach (var total in spec.Sample.FixedTotals)
        {
            if (total > 0)
                fixedRank++;
        }

        if (poisson.Rank != basis.ColumnRank.Rank || poisson.Rank < fixedRank)
            return new TableFitResult.Failure(TableFitError.RankDeficient, spec, options, bytes, basis, record);

        var fit = new TableFit(basis, options, bytes, poisson, record, fixedRank);
        var failure = fit.CheckSolution(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (failure is not null)
            return failure;

        return new TableFitResult.Regular(fit);
    }
}
