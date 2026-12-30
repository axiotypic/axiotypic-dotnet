// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Fits a hierarchical table on its active cells with a log link and a Poisson solver.</summary>
public static class LogLinear
{
    /// <summary>Fits the regular model with treatment coding and the default solver and workspace controls.</summary>
    public static TableFitResult Fit(LogLinearSpec spec) => Fit(spec, new LogLinearOptions());

    /// <summary>Fits a regular model, or a certified boundary model when the options request it.</summary>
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
    /// for ordinary inference. With <see cref="BoundaryPolicy.Extend"/>, the categorical margins alone must certify
    /// the forced zeros. The scored model must have a regular fit on the remaining cells.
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

        SupportResult.Found? face = null;
        if (options.Boundary == BoundaryPolicy.Extend && hasZero)
        {
            var limits = options.Support with { MaxWorkspaceBytes = Math.Min(options.MaxWorkspaceBytes, options.Support.MaxWorkspaceBytes) };
            var support = SupportAnalysis.Find(spec, limits, cancellationToken);
            if (support is SupportResult.Indeterminate stopped)
                return new TableFitResult.Failure(TableFitError.SupportIndeterminate, spec, options, bytes, supportFailure: stopped);
            if (support is SupportResult.Found { ForcedZeros.IsEmpty: false } found)
            {
                if (found.ForcedZeros.Length == spec.Sample.ActiveCells.Length)
                    return new TableFitResult.Failure(TableFitError.EmptySupport, spec, options, bytes);
                face = found;
            }
        }

        var design = spec.Compile(options.Coding);
        cancellationToken.ThrowIfCancellationRequested();
        var columns = scores.IsEmpty ? null : ScoreTerms.Bind(design, scores, width - spec.CandidateColumnCount);
        if (columns is not null && Array.Exists(columns, column => column.Unresolved))
            return new TableFitResult.Failure(TableFitError.RankDeficient, spec, options, bytes);
        var basis = new TableBasis(design, options.Counts.RankTolerance ?? DesignRank.DefaultTolerance, cancellationToken, columns, scores);
        cancellationToken.ThrowIfCancellationRequested();
        if (basis.HasScores && !KeepsFixedTotals(spec.Sample, basis.FittingMatrix))
            return new TableFitResult.Failure(TableFitError.RankDeficient, spec, options, bytes, basis);
        if (face is not null)
            return FitFace(basis, scores, options, face, bytes.Value, cancellationToken);

        // Offsets are already on the log scale, including when constructed from exposures.
        var offset = spec.Offset is null ? null : Offset.Fixed(design.Offsets);
        var model = new RegressionSpec(basis.FittingMatrix, Response.Poisson<long>(design.Counts), Link.Log, offset);
        var recorded = GeneralizedLinearModel.FitPoisson(model, options.Counts, cancellationToken);
        return Complete(basis, options, bytes.Value, recorded.Result, recorded.Record, cancellationToken);
    }

    private static TableFitResult FitFace(TableBasis nominal, ReadOnlySpan<ScoreTerms> scores, LogLinearOptions options,
        SupportResult.Found found, long bytes, CancellationToken token)
    {
        var spec = nominal.Design.Spec;
        var mask = new bool[spec.Table.Counts.Length];
        for (var i = 0; i < mask.Length; i++)
            mask[i] = spec.Table.Support[i] && found.Cells[i] != CellSupport.ForcedZero;
        var face = TableModels.WithCells(spec, spec.Table.Counts.ToArray(), mask);
        var combined = bytes + TableWorkspace.Estimate(face.Table.Counts.Length, face.Sample.ActiveCells.Length,
            nominal.CandidateToBasis.Length, face.Table.Axes.Count);
        if (combined is null || combined > options.MaxWorkspaceBytes)
            return new TableFitResult.Failure(TableFitError.WorkspaceLimit, spec, options, combined);

        var result = FitCore(face, scores, options with { Boundary = BoundaryPolicy.Reject }, token);
        if (result is TableFitResult.Failure failure)
            return new TableFitResult.Failure(failure.Error, spec, options, combined, nominal, failure.Record,
                failure.Rejection, failure.Cell, failure.MaximumScaledMarginError);
        return new TableFitResult.Extended(new ExtendedTableFit(nominal, found, ((TableFitResult.Regular)result).Fit));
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

    // A fit keeps a fixed total only if a constant for its cells is a combination of the columns.
    internal static bool KeepsFixedTotals(TableSample sample, DesignMatrix design)
    {
        if (sample.Kind == SamplingKind.Poisson)
            return true;

        var basis = ColumnSpace.Orthonormal(design);
        var vector = new double[design.RowCount];
        for (var i = 0; i < sample.FixedTotals.Length; i++)
        {
            for (var row = 0; row < vector.Length; row++)
                vector[row] = sample.StratumByCell[sample.ActiveCells[row]] == i ? 1 : 0;
            var size = TensorPrimitives.Norm<double>(vector);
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
