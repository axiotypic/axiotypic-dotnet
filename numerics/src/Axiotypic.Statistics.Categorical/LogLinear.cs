// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Fits a hierarchical table on its active cells with a log link and a Poisson solver.</summary>
/// <remarks>
/// Zeros in the data can force some fitted counts to zero. The largest likelihood then has no finite coefficients. By default
/// that is a failure. With <see cref="BoundaryHandling.Extend"/> the fit first proves which cells those are, leaves them out,
/// and fits the model to the others. Fienberg and Rinaldo (2012) call the result the extended maximum likelihood estimate.
/// https://doi.org/10.1214/12-AOS986
/// </remarks>
public static class LogLinear
{
    /// <summary>Fits the regular model with treatment coding and the default solver and workspace controls.</summary>
    public static TableFitResult Fit(LogLinearSpec spec) => Fit(spec, new LogLinearOptions());

    /// <summary>Fits the model with the given controls.</summary>
    /// <param name="spec">The table, the model and the sampling plan.</param>
    /// <param name="options">The controls. <see cref="LogLinearOptions.BoundaryHandling"/> decides whether a fitted count of zero is a
    /// failure.</param>
    /// <param name="cancellationToken">A token that can stop the fit.</param>
    /// <returns>A finite fit, a boundary fit if the options ask for one and the data need it, or the reason why there is neither.
    /// </returns>
    /// <remarks>
    /// With <see cref="BoundaryHandling.Extend"/>, a table with a count of zero in an active cell first needs a complete answer
    /// from <see cref="SupportAnalysis"/>. If a limit stops the search, the result is a failure, even if a finite fit exists.
    /// A table with no such zero always has a finite fit, so it needs no search.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">A control is out of range.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the request. No partial result is returned.</exception>
    public static TableFitResult Fit(LogLinearSpec spec, LogLinearOptions options, CancellationToken cancellationToken = default) =>
        FitCore(spec, [], options, cancellationToken);

    /// <summary>Fits a model with fixed score columns after the categorical columns of the specification.</summary>
    /// <param name="spec">The table, sampling plan, unordered effects and optional offset.</param>
    /// <param name="scores">The score terms in order. The fit copies the list and keeps the immutable terms.</param>
    /// <param name="options">Coding, solver and workspace controls. Omit for treatment coding and the default limits.</param>
    /// <param name="cancellationToken">A token that can stop the fit.</param>
    /// <returns>The fit or the reason why there is none. The rank and contrasts include the score columns.</returns>
    /// <remarks>
    /// Include both categorical main effects for linear-by-linear association. For separate associations within layers,
    /// include the interaction of each main effect with the layer. Use only scores chosen independently of these counts
    /// for ordinary inference. With <see cref="BoundaryHandling.Extend"/>, the categorical margins alone must prove which cells
    /// are forced to zero. The scored model must have a regular fit to the other cells.
    /// </remarks>
    /// <exception cref="ArgumentException">A score term is missing, uses another table's axes or exceeds the term or
    /// column budget of the specification.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static TableFitResult FitScored(LogLinearSpec spec, ReadOnlySpan<ScoreTerms> scores,
        LogLinearOptions? options = null, CancellationToken cancellationToken = default) =>
        FitCore(spec, scores, options ?? new LogLinearOptions(), cancellationToken);

    private static TableFitResult FitCore(LogLinearSpec spec, ReadOnlySpan<ScoreTerms> scores,
        LogLinearOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        options.Validate();

        if (scores.Length > spec.MaxTerms - spec.Terms.Count)
            throw new ArgumentException("The score terms exceed the term budget.", nameof(scores));
        var width = spec.CandidateColumnCount;
        foreach (var terms in scores)
        {
            ArgumentNullException.ThrowIfNull(terms, nameof(scores));
            if (!terms.UsesOnly(spec.Table.Axes))
                throw new ArgumentException("Use axis objects from the table for the score terms.", nameof(scores));
            if (terms.ColumnCount > spec.MaxColumns - width)
                throw new ArgumentException("The score terms exceed the column budget.", nameof(scores));
            width += terms.ColumnCount;
        }

        var bytes = TableWorkspace.Estimate(spec.Table.Counts.Length, spec.Sample.ActiveCells.Length, width, spec.Table.Axes.Count);
        if (bytes is null || bytes > options.MaxWorkspaceBytes)
            return new TableFitResult.Failure(TableFitError.WorkspaceLimit, spec, options, bytes);
        if (spec.Sample.ActiveCells.IsEmpty)
            return new TableFitResult.Failure(TableFitError.EmptySupport, spec, options, bytes);

        var hasZero = false;
        foreach (var cell in spec.Sample.ActiveCells)
        {
            cancellationToken.ThrowIfCancellationRequested();
            hasZero |= spec.Table.Counts[cell] == 0;
            if (spec.Table.Counts[cell] > int.MaxValue)
                return new TableFitResult.Failure(TableFitError.CountOverflow, spec, options, bytes, cell: cell);
        }

        if (options.BoundaryHandling == BoundaryHandling.Reject || !hasZero)
            return FitActive(spec, scores, width, options, bytes.Value, cancellationToken);

        var support = SupportAnalysis.Find(spec, options.Support.Within(options.MaxWorkspaceBytes), cancellationToken);
        if (support is not SupportResult.Found found)
            return new TableFitResult.Failure(TableFitError.SupportIndeterminate, spec, options, bytes, support: support);

        var result = found.ForcedZeros.IsEmpty ? FitActive(spec, scores, width, options, bytes.Value, cancellationToken)
            : FitFace(spec, scores, width, options, found, bytes.Value, cancellationToken);
        return result is TableFitResult.Failure failure ? new TableFitResult.Failure(failure, spec, found) : result;
    }

    // Leaves out the forced zeros. The other cells have a table of positive numbers with the same margins, so without scores
    // their fit is finite. Scores add columns, so the same cells stay forced to zero, but there can be more of them. Then this
    // fit has no finite coefficients and fails.
    private static TableFitResult FitFace(LogLinearSpec spec, ReadOnlySpan<ScoreTerms> scores, int width, LogLinearOptions options,
        SupportResult.Found support, long bytes, CancellationToken cancellationToken)
    {
        if (support.ForcedZeros.Length == spec.Sample.ActiveCells.Length)
            return new TableFitResult.Failure(TableFitError.EmptySupport, spec, options, bytes);

        // The full design stays in memory during the fit.
        var face = TableModels.WithoutCells(spec, support.ForcedZeros);
        var total = bytes + TableWorkspace.Estimate(face.Table.Counts.Length, face.Sample.ActiveCells.Length, width,
            face.Table.Axes.Count);
        if (total is null || total > options.MaxWorkspaceBytes)
            return new TableFitResult.Failure(TableFitError.WorkspaceLimit, spec, options, total);

        if (!TryFindBasis(spec, scores, width, options, total.Value, out var nominal, out var failure, cancellationToken) ||
            !TryFindBasis(face, scores, width, options, total.Value, out var basis, out failure, cancellationToken))
            return failure;
        if (!RanksMatch(nominal, basis, support, out var cell, cancellationToken))
            return new TableFitResult.Failure(TableFitError.RankDeficient, spec, options, total, basis, cell: cell);

        var result = FitBasis(basis, options, total.Value, cancellationToken);
        return result is TableFitResult.Regular { Fit: var fit }
            ? new TableFitResult.Extended(new ExtendedTableFit(nominal, support, fit)) : result;
    }

    // The proof has weights for the columns that give zero in every supported cell and a positive number in every forced zero.
    // So the rank must fall, and the supported cells determine their own log means but not that of a forced zero. A rank
    // tolerance that is too large can break this, even if the fitted counts are right.
    private static bool RanksMatch(TableBasis nominal, TableBasis face, SupportResult.Found support, out int? conflict,
        CancellationToken cancellationToken)
    {
        conflict = null;
        foreach (var cell in nominal.Design.Spec.Sample.ActiveCells)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var mean = nominal.Contrast([cell], [1]);
            var isDetermined = face.ColumnRank.IsEstimable(face.Rebind(nominal, mean, 0));
            if (nominal.ColumnRank.IsEstimable(mean) && isDetermined == (support.Cells[cell] == CellSupport.Supported))
                continue;

            conflict = cell;
            return false;
        }

        return face.ColumnRank.Rank < nominal.ColumnRank.Rank;
    }

    private static TableFitResult FitActive(LogLinearSpec spec, ReadOnlySpan<ScoreTerms> scores, int width,
        LogLinearOptions options, long bytes, CancellationToken cancellationToken) =>
        TryFindBasis(spec, scores, width, options, bytes, out var basis, out var failure, cancellationToken)
            ? FitBasis(basis, options, bytes, cancellationToken) : failure;

    // The width is the number of columns before selection, including those of the scores.
    private static bool TryFindBasis(LogLinearSpec spec, ReadOnlySpan<ScoreTerms> scores, int width, LogLinearOptions options,
        long bytes, [NotNullWhen(true)] out TableBasis? basis, [NotNullWhen(false)] out TableFitResult.Failure? failure,
        CancellationToken cancellationToken)
    {
        (basis, failure) = (null, null);
        var design = spec.Compile(options.Coding);
        cancellationToken.ThrowIfCancellationRequested();
        var columns = scores.IsEmpty ? null : ScoreTerms.Bind(design, scores, width - spec.CandidateColumnCount);
        if (columns is not null && Array.Exists(columns, column => column.Unresolved))
        {
            failure = new TableFitResult.Failure(TableFitError.RankDeficient, spec, options, bytes);
            return false;
        }

        var found = new TableBasis(design, options.Counts.RankTolerance ?? DesignRank.DefaultTolerance, cancellationToken, columns, scores);
        cancellationToken.ThrowIfCancellationRequested();
        if (!KeepsFixedTotals(found))
        {
            failure = new TableFitResult.Failure(TableFitError.RankDeficient, spec, options, bytes, found);
            return false;
        }

        basis = found;
        return true;
    }

    private static TableFitResult FitBasis(TableBasis basis, LogLinearOptions options, long bytes,
        CancellationToken cancellationToken)
    {
        // Offsets are already on the log scale, including when constructed from exposures.
        var offset = basis.Design.Spec.Offset is null ? null : Offset.Fixed(basis.Design.Offsets);
        var model = new RegressionSpec(basis.FittingMatrix, Response.Poisson<long>(basis.Design.Counts), Link.Log, offset);
        var recorded = GeneralizedLinearModel.FitPoisson(model, options.Counts, cancellationToken);
        return Complete(basis, options, bytes, recorded.Result, recorded.Record, cancellationToken);
    }

    /// <summary>Fits the model again so that its coefficients satisfy a linear hypothesis.</summary>
    /// <param name="fit">A fit without a restriction. Its table, sampling plan and controls also apply to the new fit.</param>
    /// <param name="hypothesis">Equations for the coefficients, on the schema of <see cref="TableBasis.ColumnRank"/> of the fit.
    /// <see cref="TableBasis.Contrast"/> can state them in terms of cells.</param>
    /// <param name="cancellationToken">A token that can stop the fit.</param>
    /// <returns>A new fit, or the reason why there is none. The first fit does not change.</returns>
    /// <remarks>
    /// <para>
    /// The new fit has the largest likelihood of all coefficients that satisfy the equations. Compare it with the first fit in
    /// <see cref="TableComparison.Nested"/> to test the hypothesis. The degrees of freedom are the number of independent
    /// equations, so an equation that follows from others adds none.
    /// </para>
    /// <para>
    /// If the sampling plan fixes totals, the hypothesis must hold or fail whatever those totals are. An odds ratio has this
    /// property. The log mean of one cell does not.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The first fit already has a restriction, or the hypothesis has another schema. Or the table cannot determine one of its
    /// rows, its rows contradict each other, it restricts nothing, it leaves no parameter to fit, or it depends on a total that
    /// the sampling plan fixes.
    /// </exception>
    /// <exception cref="OperationCanceledException">The token was canceled. No partial result is returned.</exception>
    public static TableFitResult FitRestricted(TableFit fit, LinearHypothesis hypothesis,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fit);
        ArgumentNullException.ThrowIfNull(hypothesis);
        cancellationToken.ThrowIfCancellationRequested();
        if (fit.Restricted is not null)
            throw new ArgumentException("Restrict the original fit, and give it every equation.", nameof(fit));

        var restriction = TableRestriction.Create(fit.Basis, hypothesis);
        var width = fit.Rank - restriction.Count;
        if (width == 0)
            throw new ArgumentException("The hypothesis leaves no parameter to fit.", nameof(hypothesis));

        var source = fit.Basis.FittingMatrix;
        var fixedPart = new double[source.RowCount];
        var columns = new double[width][];
        for (var j = 0; j < width; j++)
            columns[j] = new double[source.RowCount];
        var free = new double[width];
        for (var row = 0; row < source.RowCount; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            fixedPart[row] = restriction.Reduce(source.RowSpan(row), free);
            for (var j = 0; j < width; j++)
                columns[j][row] = free[j];
        }

        var builder = new DesignMatrixBuilder(source.RowCount);
        for (var j = 0; j < width; j++)
            builder.Continuous<double>($"free{j}", columns[j]);
        var design = builder.Build();
        if (!KeepsFixedTotals(fit.Spec.Sample, design))
        {
            throw new ArgumentException("The hypothesis depends on a total that the sampling plan fixes. Compare cells within " +
                "a fixed total, as an odds ratio does.", nameof(hypothesis));
        }

        var offset = fit.Poisson.Specification.Offset;
        if (Array.TrueForAll(restriction.Targets, value => value == 0))
            fixedPart = null;
        else
        {
            var sum = (double[])fixedPart.Clone();
            for (var row = 0; row < sum.Length && offset is not null; row++)
                sum[row] += offset.Values[row];
            offset = Offset.Fixed(sum);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var model = new RegressionSpec(design, fit.Poisson.Specification.Response, Link.Log, offset);
        var recorded = GeneralizedLinearModel.FitPoisson(model, fit.Options.Counts, cancellationToken);
        return Complete(fit.Basis, fit.Options, fit.EstimatedWorkspaceBytes, recorded.Result, recorded.Record,
            cancellationToken, restriction, fixedPart);
    }

    // The protected terms span the fixed totals by construction. Only a dropped column can change that.
    internal static bool KeepsFixedTotals(TableBasis basis)
    {
        var design = basis.Design;
        foreach (var column in basis.ColumnRank.AliasedColumns)
        {
            if (column.Index < design.Columns.Count && design.Columns[column.Index].Term.IsProtected)
                return KeepsFixedTotals(design.Spec.Sample, basis.FittingMatrix);
        }

        return true;
    }

    // A fit keeps a fixed total only if a constant for its cells is a combination of the columns.
    private static bool KeepsFixedTotals(TableSample sample, DesignMatrix design)
    {
        if (sample.Kind == SamplingKind.Poisson)
            return true;

        var basis = ColumnSpace.Orthonormal(design);
        var vector = new double[design.RowCount];
        for (var i = 0; i < sample.FixedTotals.Length; i++)
        {
            if (sample.FixedTotals[i] == 0)
                continue;

            for (var row = 0; row < vector.Length; row++)
                vector[row] = sample.StratumByCell[sample.ActiveCells[row]] == i ? 1 : 0;
            var size = PinnedPrimitives.Norm<double>(vector);
            if (!(ColumnSpace.PartOutside(basis, vector) <= ColumnSpace.LargestPartOutside * size))
                return false;
        }

        return true;
    }

    internal static TableFitResult Complete(TableBasis basis, LogLinearOptions options, long bytes,
        FitResult<PoissonFit> result, FitRecord record, CancellationToken cancellationToken,
        TableRestriction? restriction = null, double[]? fixedPart = null)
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

        if (poisson.Rank != basis.ColumnRank.Rank - (restriction?.Count ?? 0) || poisson.Rank < fixedRank)
            return new TableFitResult.Failure(TableFitError.RankDeficient, spec, options, bytes, basis, record);

        var fit = new TableFit(basis, options, bytes, poisson, record, fixedRank, restriction, fixedPart);
        var failure = fit.CheckSolution(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (failure is not null)
            return failure;

        return new TableFitResult.Regular(fit);
    }
}
