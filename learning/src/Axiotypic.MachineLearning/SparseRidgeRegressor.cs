// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>Ridge regression on features that are mostly zero, such as the words in a document.</summary>
/// <remarks>
/// It minimizes the same loss as <see cref="RidgeRegressor"/>: the sum of squared residuals plus the penalty times the
/// sum of squared slopes. The intercept has no penalty. The fit is iterative, so it is approximate, and it stops once
/// <see cref="SparseRidgeRegressionModel.ErrorBound"/> is at most the tolerance. Its memory grows with the numbers of
/// rows, columns and stored entries. It never forms a dense matrix.
/// </remarks>
public sealed class SparseRidgeRegressor : ISparseRegressor<SparseRidgeRegressionModel>
{
    internal SparseRidgeRegressor(double penalty, double tolerance, int maxIterations)
    {
        if (!double.IsFinite(penalty) || penalty <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(penalty), penalty, "The penalty must be finite and positive.");
        }

        if (!(tolerance > 0 && tolerance < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(tolerance), tolerance, "The tolerance must be between 0 and 1.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxIterations);
        Penalty = penalty;
        Tolerance = tolerance;
        MaxIterations = maxIterations;
    }

    /// <summary>Multiplier for the sum of squared slopes.</summary>
    public double Penalty { get; }

    /// <summary>Largest <see cref="SparseRidgeRegressionModel.ErrorBound"/> that a fit accepts.</summary>
    public double Tolerance { get; }

    /// <summary>Largest number of iterations before a fit fails.</summary>
    public int MaxIterations { get; }

    /// <summary>Fits a new model from one row of features and one target per observation.</summary>
    /// <remarks>
    /// The inputs are borrowed for the call. A column with the same value in every row, including one with no entries,
    /// gets a slope of zero.
    /// </remarks>
    /// <param name="features">The features, with one row per observation and no column for the intercept.</param>
    /// <param name="targets">One target per row.</param>
    /// <param name="options">Settings of the run. This fit uses one worker and makes no random choices.</param>
    /// <param name="cancellationToken">Stops the fit between iterations.</param>
    /// <exception cref="ArgumentException">There are no rows or no columns, the number of targets differs from the
    /// number of rows, or a value is not finite.</exception>
    /// <exception cref="InvalidOperationException">The fit did not reach the tolerance.</exception>
    /// <exception cref="OverflowException">A coefficient is outside the finite double range.</exception>
    public SparseRidgeRegressionModel Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets,
        FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        cancellationToken.ThrowIfCancellationRequested();
        _ = FitOptions.Resolve(options);
        SparseData.ValidateTraining(features, targets);
        var model = SparseRidgeSolver.Fit(features, targets, this, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return model;
    }
}
