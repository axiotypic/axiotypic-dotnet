// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Learning;

public static partial class Validation
{
    // Each of these has the priority of the dense overload with the same parameters, less three. An F# function that
    // passes its own parameters on, without types, then still gets a dense one. F# 11 ignores the priority unless the
    // project uses the preview language version. There, a function that takes a RegressionMetric can need a type for its
    // plan or features.

    /// <summary>
    /// Fits and tests a plan on each fold of a split of sparse features, and scores it with root mean squared error.
    /// </summary>
    [OverloadResolutionPriority(-3)]
    public static CrossValidationResult CrossValidate<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split)
        where TModel : ISparseRegressionModel
        => CrossValidate(plan, features, targets, split, Metrics.RootMeanSquaredError, null, default);

    /// <summary>
    /// Fits and tests a plan on each fold of sparse features with the specified options, and scores it with root mean
    /// squared error.
    /// </summary>
    [OverloadResolutionPriority(-2)]
    public static CrossValidationResult CrossValidate<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, FitOptions? options)
        where TModel : ISparseRegressionModel
        => CrossValidate(plan, features, targets, split, Metrics.RootMeanSquaredError, options, default);

    /// <summary>
    /// Fits and tests a plan on each fold of sparse features, unless canceled, and scores it with root mean squared
    /// error.
    /// </summary>
    [OverloadResolutionPriority(-3)]
    public static CrossValidationResult CrossValidate<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
        => CrossValidate(plan, features, targets, split, Metrics.RootMeanSquaredError, null, cancellationToken);

    /// <summary>
    /// Fits and tests a plan on each fold of sparse features with the specified options, unless canceled, and scores it
    /// with root mean squared error.
    /// </summary>
    [OverloadResolutionPriority(-1)]
    public static CrossValidationResult CrossValidate<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, FitOptions? options,
        CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
        => CrossValidate(plan, features, targets, split, Metrics.RootMeanSquaredError, options, cancellationToken);

    /// <summary>Fits and scores each fold and all held-out rows of sparse features with the specified metric.</summary>
    [OverloadResolutionPriority(-3)]
    public static CrossValidationResult CrossValidate<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, RegressionMetric metric)
        where TModel : ISparseRegressionModel
        => CrossValidate(plan, features, targets, split, metric, null, default);

    /// <summary>
    /// Fits and scores each fold and all held-out rows of sparse features with the specified metric and options.
    /// </summary>
    [OverloadResolutionPriority(-2)]
    public static CrossValidationResult CrossValidate<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, RegressionMetric metric,
        FitOptions? options)
        where TModel : ISparseRegressionModel
        => CrossValidate(plan, features, targets, split, metric, options, default);

    /// <summary>
    /// Fits and scores each fold and all held-out rows of sparse features with the specified metric, unless canceled.
    /// </summary>
    [OverloadResolutionPriority(-3)]
    public static CrossValidationResult CrossValidate<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, RegressionMetric metric,
        CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
        => CrossValidate(plan, features, targets, split, metric, null, cancellationToken);

    /// <summary>Fits and tests a plan on each fold of a split of sparse features, and scores each fold and all the
    /// predictions together.</summary>
    /// <remarks>
    /// Each fit receives a sparse matrix with only the training rows, in source order. It keeps every column, including
    /// those with no entry in a training row. The same seed and split hold out the same rows as for dense features. The
    /// rules for rows that no fold holds out, several workers, failed folds and cancellation are the same too.
    /// </remarks>
    /// <exception cref="ArgumentException">The split does not suit the number of rows, there are no columns, the number of
    /// targets differs from the number of rows, a target is not finite, a feature is infinite, or a feature is missing
    /// and the plan does not accept it.</exception>
    [OverloadResolutionPriority(-3)]
    public static CrossValidationResult CrossValidate<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, RegressionMetric metric,
        FitOptions? options, CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
        => Validate(plan, features, targets, split, metric, options, keepModels: false, cancellationToken);

    /// <summary>Scores a sparse plan with the specified metric and keeps each fold's fitted model.</summary>
    /// <remarks>The same rules as for <c>CrossValidate</c> apply. Each model stays in memory as long as the result does.</remarks>
    /// <exception cref="ArgumentException">The data have the wrong shape, the split does not suit the rows, a target
    /// is not finite, a feature is infinite, or a feature is missing and the plan does not accept it.</exception>
    [OverloadResolutionPriority(-3)]
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, RegressionMetric metric,
        FitOptions? options, CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
        => (CrossValidationResult<TModel>)Validate(plan, features, targets, split, metric, options,
            keepModels: true, cancellationToken);

    private static CrossValidationResult Validate<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, RegressionMetric metric,
        FitOptions? options, bool keepModels, CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(split);
        ArgumentNullException.ThrowIfNull(metric);
        cancellationToken.ThrowIfCancellationRequested();

        var run = FitOptions.Resolve(options);
        SparseData.ValidateTraining(features, targets, plan.AcceptsMissingFeatures);
        return Run(features.RowCount, targets, split, (actual, predicted, _) => metric(actual, predicted), run,
            FoldFitOf(plan, features, cancellationToken), keepModels, cancellationToken);
    }

    private static FoldFit<TModel> FoldFitOf<TModel>(ISparseRegressor<TModel> plan, SparseMatrix<double> features,
        CancellationToken cancellationToken, double[]? fitWeights = null)
        where TModel : ISparseRegressionModel
        => (_, trainRows, trainTargets, testRows, fitOptions, measurements) =>
        {
            var training = SelectRows(features, trainRows, cancellationToken);
            var weights = fitWeights is null ? null : RowWeights.Select(fitWeights, trainRows);
            measurements?.StartFit();
            var model = FitPlan(plan, training, trainTargets, weights, fitOptions, cancellationToken);
            measurements?.StartPrediction();
            cancellationToken.ThrowIfCancellationRequested();
            var estimates = new double[testRows.Length];
            model.PredictInto(SelectRows(features, testRows, cancellationToken), estimates);
            measurements?.EndPrediction();
            if (measurements is { IncludeTraining: true })
            {
                cancellationToken.ThrowIfCancellationRequested();
                measurements.TrainingPredictions = new double[trainRows.Length];
                model.PredictInto(training, measurements.TrainingPredictions);
            }

            return (model, estimates);
        };

    private static SparseMatrix<double> SelectRows(SparseMatrix<double> features, int[] selected,
        CancellationToken cancellationToken)
    {
        // Selecting many rows takes time and does not check the token. PredictInto cannot check it either.
        var matrix = features.SelectRows(selected);
        cancellationToken.ThrowIfCancellationRequested();
        return matrix;
    }
}
