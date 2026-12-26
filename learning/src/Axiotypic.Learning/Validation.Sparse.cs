// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

public static partial class Validation
{
    // Each of these has a lower priority than the dense overload with the same parameters. An F# function that passes its
    // own parameters on, without types, then still gets the dense one. F# 11 ignores the priority unless the project uses
    // the preview language version, so there the function needs a type for its plan or features.

    /// <summary>Runs K-fold cross-validation on sparse features with root mean squared error.</summary>
    [OverloadResolutionPriority(-1)]
    public static CrossValidationResult CrossValidate<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, KFoldSplit split)
        where TModel : ISparseRegressionModel
        => CrossValidate(plan, features, targets, split, Metrics.RootMeanSquaredError);

    /// <summary>Runs K-fold cross-validation on sparse features with root mean squared error and the specified fit
    /// options.</summary>
    // As for dense features, a higher priority than the others makes CrossValidate(..., new() { Seed = 42 }) compile.
    public static CrossValidationResult CrossValidate<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, KFoldSplit split, FitOptions? options)
        where TModel : ISparseRegressionModel
        => CrossValidate(plan, features, targets, split, Metrics.RootMeanSquaredError, options);

    /// <summary>Runs cancelable K-fold cross-validation on sparse features with root mean squared error.</summary>
    [OverloadResolutionPriority(-1)]
    public static CrossValidationResult CrossValidate<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, KFoldSplit split, CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
        => CrossValidate(plan, features, targets, split, Metrics.RootMeanSquaredError, null, cancellationToken);

    /// <summary>Runs cancelable K-fold cross-validation on sparse features with root mean squared error and specified
    /// fit options.</summary>
    [OverloadResolutionPriority(-1)]
    public static CrossValidationResult CrossValidate<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, KFoldSplit split, FitOptions? options,
        CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
        => CrossValidate(plan, features, targets, split, Metrics.RootMeanSquaredError, options, cancellationToken);

    /// <summary>Runs K-fold cross-validation on sparse features, scoring each fold and the complete set of
    /// predictions.</summary>
    /// <remarks>
    /// Each fit receives a sparse matrix with only the training rows, in source order. It keeps every column, including
    /// those with no entry in a training row. The same seed and split hold out the same rows as for dense features. The
    /// rules for several workers, failed folds and cancellation are the same too.
    /// </remarks>
    /// <exception cref="ArgumentException">There are fewer rows than folds or no columns, the number of targets differs
    /// from the number of rows, or a value is not finite.</exception>
    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them. The
    // types of the plan and the features already decide here, so these are the defaults of the dense overload.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters
    [OverloadResolutionPriority(-1)]
    public static CrossValidationResult CrossValidate<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, KFoldSplit split, RegressionMetric metric,
        FitOptions? options = null, CancellationToken cancellationToken = default)
#pragma warning restore RS0026
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(split);
        ArgumentNullException.ThrowIfNull(metric);
        cancellationToken.ThrowIfCancellationRequested();

        var run = FitOptions.Resolve(options);
        SparseData.ValidateTraining(features, targets);
        return Run(features.RowCount, targets, split, metric, run, FitAndPredict, cancellationToken);

        double[] FitAndPredict(int[] trainRows, double[] trainTargets, int[] testRows, FitOptions fitOptions)
        {
            var model = plan.Fit(SelectRows(trainRows), trainTargets, fitOptions, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var estimates = new double[testRows.Length];
            model.PredictInto(SelectRows(testRows), estimates);
            return estimates;
        }

        SparseMatrix<double> SelectRows(int[] selected)
        {
            // Selecting many rows takes time and does not check the token. PredictInto cannot check it either.
            var matrix = features.SelectRows(selected);
            cancellationToken.ThrowIfCancellationRequested();
            return matrix;
        }
    }
}
