// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Fits the probabilities of unordered classes together, from counts with a fixed total in each profile.</summary>
/// <remarks>
/// The log of the ratio of the probabilities of two classes is a sum of the design columns times coefficients. Each class has
/// its own coefficients. With two classes this is logistic regression.
/// </remarks>
public static class MultinomialLogit
{
    /// <summary>Fits with the first class as the reference and the default limits.</summary>
    public static CategoryResult Fit(CategoricalResponseSpec spec) => Fit(spec, new CategoryFitOptions());

    /// <summary>Finds the coefficients with the largest joint likelihood.</summary>
    /// <param name="spec">The counts and the predictors. A profile with no trials adds nothing to the fit.</param>
    /// <param name="options">The coding of the classes and the limits. The coding does not change the fitted model.</param>
    /// <param name="cancellationToken">A token that can stop the fit.</param>
    /// <returns>The fit, or the reason why there is none.</returns>
    /// <exception cref="ArgumentException">The coding names an axis other than the classes.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An option is outside its range.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled. No partial result is returned.</exception>
    public static CategoryResult Fit(CategoricalResponseSpec spec, CategoryFitOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        options.Validate();
        var coding = ResolveCoding(spec, options);

        var bytes = CategoryWorkspace.Estimate(spec);
        if (bytes is null || bytes > options.MaxWorkspaceBytes)
            return Failure(CategoryFitError.WorkspaceLimit);
        if (spec.Design.Missing.Count != 0)
            return Failure(CategoryFitError.MissingData);

        var response = spec.Response;
        int[] rows = [.. Enumerable.Range(0, response.Count).Where(row => response.Trials[row] > 0)];
        if (rows.Length == 0)
            return Failure(CategoryFitError.NoTrials);

        var columns = DesignRank.Find(SelectRows(spec.Design, rows), options.Counts.RankTolerance ?? DesignRank.DefaultTolerance);
        cancellationToken.ThrowIfCancellationRequested();
        if (columns.Rank < spec.Design.ColumnCount)
        {
            return new CategoryResult.Failure(CategoryFitError.RankDeficient, spec, options, bytes)
            {
                AliasedColumns = [.. columns.AliasedColumns.Select(column => spec.Design.Schema.Columns[column.Index])],
            };
        }

        var solver = new MultinomialSolver(response, spec.Design, rows, cancellationToken);
        var outcome = solver.Prepare();
        if (outcome == MultinomialSolver.Outcome.Converged)
        {
            if (FindMissingClass(response) is { } missing && solver.ContainsConstant())
                return new CategoryResult.Failure(CategoryFitError.MissingClass, spec, options, bytes) { MissingClass = missing };
            outcome = solver.Run(options.Counts.MaxIterations, options.Counts.Tolerance);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (outcome != MultinomialSolver.Outcome.Converged)
        {
            var error = outcome switch
            {
                MultinomialSolver.Outcome.RankDeficient => CategoryFitError.RankDeficient,
                MultinomialSolver.Outcome.Separated => CategoryFitError.Separated,
                _ => CategoryFitError.NotConverged,
            };
            return new CategoryResult.Failure(error, spec, options, bytes) { Iterations = solver.Iterations };
        }

        var fit = new CategoryFit(spec, options, coding, bytes.Value, rows, solver);
        if (!(fit.MaximumScaledScoreError <= Math.Max(1e-9, double.ExpM1(options.Counts.Tolerance)))
            || !double.IsFinite(fit.LogLikelihood))
        {
            return new CategoryResult.Failure(CategoryFitError.InvalidSolution, spec, options, bytes)
            {
                Iterations = solver.Iterations,
                MaximumScaledScoreError = fit.MaximumScaledScoreError,
            };
        }

        return new CategoryResult.Regular(fit);

        CategoryResult.Failure Failure(CategoryFitError error) => new(error, spec, options, bytes);
    }

    private static TableCoding ResolveCoding(CategoricalResponseSpec spec, CategoryFitOptions options)
    {
        try
        {
            return options.Coding.Resolve(spec.Classes);
        }
        catch (ArgumentException exception)
        {
            throw new ArgumentException("The coding must be for the classes of the response.", nameof(options), exception);
        }
    }

    private static int? FindMissingClass(MultinomialResponse response)
    {
        var isObserved = new bool[response.CategoryCount];
        for (var cell = 0; cell < response.Counts.Length; cell++)
            isObserved[cell % isObserved.Length] |= response.Counts[cell] > 0;
        var missing = Array.IndexOf(isObserved, false);
        return missing < 0 ? null : missing;
    }

    // A row with no trials says nothing about the coefficients, so it must not make a column look independent.
    private static DesignMatrix SelectRows(DesignMatrix design, int[] rows)
    {
        if (rows.Length == design.RowCount)
            return design;

        var builder = new DesignMatrixBuilder(rows.Length);
        for (var j = 0; j < design.ColumnCount; j++)
            builder.Continuous<double>($"column{j}", Array.ConvertAll(rows, row => design[row, j]));
        return builder.Build();
    }
}
