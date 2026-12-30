// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Fits linear models to functions of counts by weighted least squares, without iteration.</summary>
/// <remarks>
/// Use <see cref="FitCorrelated"/> for functions that share counts. The other methods use diagonal weights and
/// allow for the effect of fixed totals on the logs of the counts in a table.
/// </remarks>
public static class CategoricalWls
{
    // The largest correlation that counts as rounding. Rounding leaves about 1e-16 for each count.
    private const double LargestCorrelation = 1e-10;

    /// <summary>Fits a log-linear model to the logs of the observed counts, with treatment coding and the default controls.
    /// </summary>
    /// <inheritdoc cref="Fit(LogLinearSpec, LogLinearOptions, CancellationToken)"/>
    public static TableWlsResult Fit(LogLinearSpec spec) => Fit(spec, new LogLinearOptions());

    /// <summary>Fits a log-linear model to the logs of the observed counts.</summary>
    /// <param name="spec">The table, the model and the sampling plan.</param>
    /// <param name="options">The coding, the workspace limit and the rank tolerance. There is no iteration for the other
    /// controls to govern, and no count of zero that could force a fitted count to zero.</param>
    /// <param name="cancellationToken">A token that can stop the fit.</param>
    /// <remarks>
    /// The variance of the log of a count is close to the reciprocal of its mean, so the observed count is the weight. The sum
    /// of squares equals the Wald statistic of <see cref="SamplingInference.WaldTest"/> for this model on a fit that has a
    /// parameter for every cell.
    /// </remarks>
    /// <returns>The fit, or the reason why there is none. The fit can need more than
    /// <see cref="LogLinearOptions.MaxWorkspaceBytes"/>, the table can have no active cell, too few columns can be independent,
    /// or a fitted count can be outside the range of a double.</returns>
    /// <exception cref="ArgumentException">An active cell has a count of zero, so it has no log.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A control is out of range.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static TableWlsResult Fit(LogLinearSpec spec, LogLinearOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        options.Validate();
        if (Refuse(spec, options, out var bytes) is { } failure)
            return failure;

        var weights = new double[spec.Sample.ActiveCells.Length];
        for (var row = 0; row < weights.Length; row++)
        {
            var cell = spec.Sample.ActiveCells[row];
            weights[row] = spec.Table.Counts[cell];
            if (weights[row] == 0)
            {
                throw new ArgumentException($"Cell {cell} has a count of zero, so it has no log. Fit a larger model by maximum " +
                    $"likelihood and use {nameof(FitWithin)}.", nameof(spec));
            }
        }

        return FitLogs(spec, options, bytes, weights, null, cancellationToken);
    }

    /// <summary>Fits a log-linear model to the logs of the fitted counts of a larger model.</summary>
    /// <param name="larger">A fit by maximum likelihood of a model that contains the new one. Its controls also apply to the
    /// new fit.</param>
    /// <param name="spec">The new model, for the same table and sampling plan.</param>
    /// <param name="cancellationToken">A token that can stop the fit.</param>
    /// <remarks>
    /// <para>
    /// This is Koch's variant for tables with zero counts. The larger model can have a positive fitted count in a cell whose
    /// observed count is zero, so each log and each weight exists. See section 10.6 of
    /// <see href="https://doi.org/10.1007/978-3-031-69038-9">Christensen (2025)</see>.
    /// </para>
    /// <para>
    /// The fitted counts already satisfy the larger model. So the sum of squares tests the new model within the larger one, and
    /// its degrees of freedom are the difference between the two ranks. It equals
    /// <see cref="SamplingInference.WaldTest"/> on the larger fit. The larger model needs a check of its own.
    /// </para>
    /// </remarks>
    /// <returns>The fit, or the reason why there is none, as <see cref="Fit(LogLinearSpec, LogLinearOptions, CancellationToken)"/>
    /// gives it.</returns>
    /// <exception cref="ArgumentException">The two models do not describe the same experiment, or the larger one does not contain
    /// the new one and at least one more parameter.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static TableWlsResult FitWithin(TableFit larger, LogLinearSpec spec, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(larger);
        ArgumentNullException.ThrowIfNull(spec);
        cancellationToken.ThrowIfCancellationRequested();
        TableComparison.CheckExperiment(spec, larger.Spec, nameof(spec));
        return Refuse(spec, larger.Options, out var bytes) is { } failure ? failure
            : FitLogs(spec, larger.Options, bytes, larger.Poisson.FittedValues.ToArray(), larger, cancellationToken);
    }

    /// <summary>Fits a linear model to functions of counts, such as proportions or mean scores.</summary>
    /// <param name="functions">The functions with their covariance. <see cref="GskTransform"/> makes them from observed counts.
    /// </param>
    /// <param name="design">One row of predictors for each function, in the same order.</param>
    /// <remarks>
    /// The functions must be independent, as they are if each one uses the counts of another fixed total. Each weight is the
    /// reciprocal of an estimated variance.
    /// </remarks>
    /// <returns>The fit, or <see cref="RankDeficient"/> if rounding hides a column of the design after each row is multiplied
    /// by the root of its weight. A column that repeats others does not cause that. <see cref="CategoricalWlsFit.ColumnRank"/>
    /// lists it, and the fit leaves it out.</returns>
    /// <exception cref="ArgumentException">Two functions are correlated, a function has no variance and so no weight, or the
    /// design has missing values or another number of rows.</exception>
    /// <exception cref="OverflowException">The sum of squares is outside the range of a double.</exception>
    public static FitResult<CategoricalWlsFit> Fit(TableEstimate functions, DesignMatrix design)
    {
        ArgumentNullException.ThrowIfNull(functions);
        ArgumentNullException.ThrowIfNull(design);
        var count = functions.Values.Length;
        if (design.RowCount != count)
            throw new ArgumentException($"Expected {count} rows, one for each function.", nameof(design));

        var weights = new double[count];
        var errors = new double[count];
        for (var i = 0; i < count; i++)
        {
            errors[i] = Math.Sqrt(functions.Covariance[i, i]);
            weights[i] = 1 / functions.Covariance[i, i];
            if (!(weights[i] > 0) || !double.IsFinite(weights[i]))
            {
                throw new ArgumentException($"Function {i} has a variance of {functions.Covariance[i, i]}, which gives no weight. " +
                    "A proportion of zero or one has an estimated variance of zero.", nameof(functions));
            }

            for (var j = 0; j < i; j++)
            {
                if (Math.Abs(functions.Covariance[i, j]) > LargestCorrelation * errors[i] * errors[j])
                {
                    throw new ArgumentException($"Functions {j} and {i} are correlated. This fit needs independent functions.",
                        nameof(functions));
                }
            }
        }

        return FitRows(design,
            new WlsRows(functions.Values.ToArray(), new double[count], weights, WlsReference.Functions, count, functions));
    }

    /// <summary>Fits a linear model to functions of counts using their full delta covariance at unit scale.</summary>
    /// <param name="functions">The functions and their covariance, for example from <see cref="GskTransform.Proportions"/>.</param>
    /// <param name="design">One row for each function, in the same order. The fit keeps the original schema for contrasts.</param>
    /// <remarks>
    /// Each function needs a positive variance. Eigenvalues of the correlation matrix within 10⁻¹² of the largest
    /// in relative magnitude count as zero. Each corresponding combination of functions fixes an equation on the means,
    /// such as the sum of a set of probabilities. Only the remaining directions enter generalized least squares.
    /// Use this approximation only when the constraints are exact and every count behind the functions is large enough.
    /// </remarks>
    /// <returns>The fit, <see cref="RankDeficient"/> if the design has no independent column or the numerical fit loses
    /// rank, or <see cref="NotConverged"/> if the solver fails to converge.</returns>
    /// <exception cref="ArgumentException">The design is incomplete, has a different number of rows or contradicts a
    /// fixed combination. Or a variance is zero or the covariance is indefinite.</exception>
    /// <exception cref="OverflowException">A transformed value or result is outside the range of a double.</exception>
    public static FitResult<GskFit> FitCorrelated(TableEstimate functions, DesignMatrix design)
    {
        ArgumentNullException.ThrowIfNull(functions);
        ArgumentNullException.ThrowIfNull(design);
        if (design.RowCount != functions.Values.Length || design.Missing.Count != 0)
            throw new ArgumentException("Expected a complete design row for each function.", nameof(design));

        return GskProjection.Fit(functions, design);
    }

    /// <summary>Takes one step of maximum likelihood toward a model, from the fit of another model for the same counts.</summary>
    /// <param name="reference">A fit by maximum likelihood, usually of a larger model that contains the new one.</param>
    /// <param name="spec">The new model. It must have the response and offset objects of the reference, as
    /// <see cref="RegressionSpec.Without"/> gives it.</param>
    /// <remarks>
    /// <para>
    /// The response is the working response of Fisher scoring. It is the linear predictor of the reference plus the difference
    /// between the count and its mean, divided by the variance of the count. The weight is that variance. More steps would
    /// lead to the fit by maximum likelihood of the new model, so compare the two if the decision is close.
    /// </para>
    /// <para>
    /// If the reference contains the new model, the sum of squares is the Pearson statistic of the reference plus the Wald
    /// statistic of the terms that the new model leaves out. If the new model is the reference, the coefficients do not
    /// change. If the reference leaves out terms that matter, its weights are wrong, and so are the standard errors.
    /// </para>
    /// </remarks>
    /// <returns>The fit, or <see cref="RankDeficient"/> as <see cref="Fit(TableEstimate, DesignMatrix)"/> gives it.</returns>
    /// <exception cref="ArgumentException">
    /// The two models do not share one response object and one offset object, the design has missing values, or the new model
    /// has group effects. Or the reference gives a count a variance of zero after rounding.
    /// </exception>
    /// <exception cref="InvalidOperationException">The reference has no training rows, because it was loaded.</exception>
    /// <exception cref="OverflowException">The sum of squares is outside the range of a double.</exception>
    public static FitResult<CategoricalWlsFit> OneStep(CountFit reference, RegressionSpec spec)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(spec);
        var source = reference.Specification;
        if (spec.Response != source.Response || spec.Offset != source.Offset)
            throw new ArgumentException("Use the response and offset objects of the reference.", nameof(spec));
        CheckRows(spec, nameof(spec));

        var response = source.LinearPredictor(reference.Coefficients);
        var weights = new double[response.Length];
        for (var row = 0; row < weights.Length; row++)
        {
            // The variance of a binomial count is N p (1 − p). From the log odds, neither p nor 1 − p loses digits.
            var tail = Math.Exp(-Math.Abs(response[row]));
            weights[row] = spec.Response is BinomialResponse counts
                ? counts.Trials[row] * tail / ((1 + tail) * (1 + tail)) : reference.FittedValues[row];
            response[row] += reference.PearsonResiduals[row] / Math.Sqrt(weights[row]);
            if (!(weights[row] > 0) || !double.IsFinite(response[row]))
                throw new ArgumentException($"The reference gives row {row} a variance of zero.", nameof(reference));
        }

        return FitRows(spec, response, weights, WlsReference.OneStep, reference);
    }

    /// <summary>Tests a model against a larger one that contains it, from two fits to the same functions of the same counts.
    /// </summary>
    /// <param name="reduced">The fit of the smaller model, which is the null hypothesis.</param>
    /// <param name="full">The fit of the larger model.</param>
    /// <returns>The difference between the two sums of squares, with its chi-squared probability. The degrees of freedom are the
    /// difference between the ranks.</returns>
    /// <remarks>
    /// <para>The scale is one in both fits, so the difference is not divided by a residual variance.</para>
    /// <para>
    /// Both fits must come from one method and one source. The source is the <see cref="TableEstimate"/> of the functions, the
    /// response object and the added number of <see cref="EmpiricalLogits"/>, the reference of <see cref="OneStep"/> or the
    /// larger fit of <see cref="FitWithin"/>. Equal numbers in another object can come from other people. Two fits to the
    /// observed counts of a table need equal tables and sampling plans, and their codings can differ.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The fits differ in their source, offsets or experiment. Or the larger model does not
    /// contain the smaller one and at least one more parameter.</exception>
    public static WaldTestResult Compare(CategoricalWlsFit reduced, CategoricalWlsFit full)
    {
        ArgumentNullException.ThrowIfNull(reduced);
        ArgumentNullException.ThrowIfNull(full);
        if (reduced is TableWlsFit first && full is TableWlsFit second)
            TableComparison.CheckExperiment(first.Spec, second.Spec, nameof(reduced));
        if (!reduced.Rows.HasSourceOf(full.Rows))
        {
            throw new ArgumentException("The two fits do not have the same source. Use one method, and give it the same object " +
                "of functions, response, reference or larger fit.", nameof(reduced));
        }

        // One source gives one response and one set of weights. The offsets can still differ.
        if (!reduced.Rows.Offset.AsSpan().SequenceEqual(full.Rows.Offset))
            throw new ArgumentException("The two fits do not have the same offsets.", nameof(reduced));
        if (reduced.Rank >= full.Rank)
            throw new ArgumentException("The first fit does not have fewer parameters than the second.", nameof(reduced));
        if (!full.Contains(reduced))
            throw new ArgumentException("The second model does not contain the first.", nameof(reduced));

        // The difference between two large sums would lose digits. The residuals of the larger fit are orthogonal to the change
        // in the residuals, so the sum of the squared changes is that difference.
        var statistic = 0.0;
        for (var row = 0; row < full.Residuals.Length; row++)
        {
            var change = reduced.Residuals[row] - full.Residuals[row];
            statistic += change * change;
        }

        var df = full.Rank - reduced.Rank;
        return new WaldTestResult(statistic, df, null, new ChiSquaredDistribution(df).UpperProbability(statistic));
    }

    /// <summary>Refuses a specification whose rows are incomplete or not independent.</summary>
    internal static void CheckRows(RegressionSpec spec, string parameter)
    {
        if (spec.Varying.Count != 0)
            throw new ArgumentException("This fit has no group effects.", parameter);
        if (spec.Missing.Count != 0)
            throw new ArgumentException($"Row {spec.Missing[0].Row} has a missing value.", parameter);
    }

    internal static FitResult<CategoricalWlsFit> FitRows(RegressionSpec spec, double[] response, double[] weights,
        WlsReference reference, object source, double added = 0)
    {
        var offset = spec.Offset is null ? new double[response.Length] : spec.Offset.Values.ToArray();
        return FitRows(spec.Design, new WlsRows(response, offset, weights, reference, response.Length, source, added));
    }

    private static FitResult<CategoricalWlsFit> FitRows(DesignMatrix design, WlsRows rows)
    {
        var rank = DesignRank.Find(design);
        int[] columns = [.. rank.IndependentColumns.Select(column => column.Index)];
        if (WeightedLeastSquares.Create(design, columns, rows, null, CancellationToken.None) is not { } solution)
            return new RankDeficient();

        var fit = new CategoricalWlsFit(rank, rows, solution);
        return double.IsFinite(fit.SumOfSquares) ? fit
            : throw new OverflowException("The sum of squares is outside the range of a double.");
    }

    // Returns the reason not to start, before anything allocates an array with one place for each cell.
    private static TableWlsResult.Failure? Refuse(LogLinearSpec spec, LogLinearOptions options, out long bytes)
    {
        var estimate = TableWorkspace.Estimate(spec);
        bytes = estimate.GetValueOrDefault();
        if (estimate is null || bytes > options.MaxWorkspaceBytes)
            return new TableWlsResult.Failure(TableFitError.WorkspaceLimit, spec, options, estimate);

        return spec.Sample.ActiveCells.IsEmpty
            ? new TableWlsResult.Failure(TableFitError.EmptySupport, spec, options, estimate) : null;
    }

    private static TableWlsResult FitLogs(LogLinearSpec spec, LogLinearOptions options, long bytes, double[] weights,
        TableFit? larger, CancellationToken cancellationToken)
    {
        var design = spec.Compile(options.Coding);
        cancellationToken.ThrowIfCancellationRequested();
        var basis = new TableBasis(design, options.Counts.RankTolerance ?? DesignRank.DefaultTolerance, cancellationToken);
        if (larger is not null)
        {
            if (basis.ColumnRank.Rank >= larger.Rank)
                throw new ArgumentException("The new model does not have fewer parameters than the larger one.", nameof(spec));

            // A restriction with a target other than zero moves the larger model away from every model of a specification.
            if (!larger.FixedPart.IsEmpty || !ColumnSpace.Contains(ColumnSpace.Orthonormal(larger.Columns), basis.Matrix))
                throw new ArgumentException("The larger model does not contain the new one.", nameof(spec));
        }

        // A large rank tolerance can leave out a column that a fixed total needs.
        if (!LogLinear.KeepsFixedTotals(spec.Sample, basis.Matrix))
            return Fail(TableFitError.RankDeficient);

        // The offsets are already logs. A table without them has none at all.
        var offset = new double[weights.Length];
        design.Offsets.CopyTo(offset);
        var rows = new WlsRows(Array.ConvertAll(weights, Math.Log), offset, weights,
            larger is null ? WlsReference.ObservedCounts : WlsReference.LargerModel, larger?.Rank ?? weights.Length, larger);
        int[] columns = [.. Enumerable.Range(0, basis.ColumnRank.Rank)];
        if (WeightedLeastSquares.Create(basis.Matrix, columns, rows, spec.Sample, cancellationToken) is not { } solution)
            return Fail(TableFitError.RankDeficient);

        // Outside the active cells a fitted count is exactly zero. In them it can only be zero by rounding. If all these counts are
        // in range, so is the sum of squares.
        var fit = new TableWlsFit(basis, rows, solution);
        foreach (var cell in design.RowToCell)
        {
            if (!(fit.FittedCounts[cell] > 0) || !double.IsFinite(fit.FittedCounts[cell]))
                return Fail(TableFitError.InvalidSolution, cell);
        }

        return new TableWlsResult.Fitted(fit);

        TableWlsResult.Failure Fail(TableFitError error, int? place = null) => new(error, spec, options, bytes, basis, place);
    }
}
