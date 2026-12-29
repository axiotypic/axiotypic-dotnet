// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

public static partial class Validation
{
    // Match the overloads and priorities of CrossValidate so callers can change just the method name.
    /// <summary>Keeps each model and scores its fold with root mean squared error.</summary>
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(IRegressor<TModel> plan,
        Tensor<double> features, double[] targets, ValidationSplit split)
        where TModel : IRegressionModel
        => CrossValidateWithModels(plan, features, targets, split, Metrics.RootMeanSquaredError, null, default);

    /// <summary>Keeps each model and scores its fold with root mean squared error and options.</summary>
    [OverloadResolutionPriority(1)]
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(IRegressor<TModel> plan,
        Tensor<double> features, double[] targets, ValidationSplit split, FitOptions? options)
        where TModel : IRegressionModel
        => CrossValidateWithModels(plan, features, targets, split, Metrics.RootMeanSquaredError, options, default);

    /// <summary>Keeps each model and scores its fold with root mean squared error, unless canceled.</summary>
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(IRegressor<TModel> plan,
        Tensor<double> features, double[] targets, ValidationSplit split, CancellationToken cancellationToken)
        where TModel : IRegressionModel
        => CrossValidateWithModels(plan, features, targets, split, Metrics.RootMeanSquaredError,
            null, cancellationToken);

    /// <summary>
    /// Keeps each model and scores its fold with root mean squared error and options, unless canceled.
    /// </summary>
    [OverloadResolutionPriority(2)]
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(IRegressor<TModel> plan,
        Tensor<double> features, double[] targets, ValidationSplit split, FitOptions? options,
        CancellationToken cancellationToken)
        where TModel : IRegressionModel
        => CrossValidateWithModels(plan, features, targets, split, Metrics.RootMeanSquaredError,
            options, cancellationToken);

    /// <summary>Keeps each model and scores its fold with the specified metric.</summary>
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(IRegressor<TModel> plan,
        Tensor<double> features, double[] targets, ValidationSplit split, RegressionMetric metric)
        where TModel : IRegressionModel
        => CrossValidateWithModels(plan, features, targets, split, metric, null, default);

    /// <summary>Keeps each model and scores its fold with the specified metric and options.</summary>
    [OverloadResolutionPriority(1)]
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(IRegressor<TModel> plan,
        Tensor<double> features, double[] targets, ValidationSplit split, RegressionMetric metric, FitOptions? options)
        where TModel : IRegressionModel
        => CrossValidateWithModels(plan, features, targets, split, metric, options, default);

    /// <summary>Keeps each model and scores its fold with the specified metric, unless canceled.</summary>
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(IRegressor<TModel> plan,
        Tensor<double> features, double[] targets, ValidationSplit split, RegressionMetric metric,
        CancellationToken cancellationToken)
        where TModel : IRegressionModel
        => CrossValidateWithModels(plan, features, targets, split, metric, null, cancellationToken);

    /// <summary>Keeps each sparse model and scores its fold with root mean squared error.</summary>
    [OverloadResolutionPriority(-3)]
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split)
        where TModel : ISparseRegressionModel
        => CrossValidateWithModels(plan, features, targets, split, Metrics.RootMeanSquaredError, null, default);

    /// <summary>Keeps each sparse model and scores its fold with root mean squared error and options.</summary>
    [OverloadResolutionPriority(-2)]
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, FitOptions? options)
        where TModel : ISparseRegressionModel
        => CrossValidateWithModels(plan, features, targets, split, Metrics.RootMeanSquaredError, options, default);

    /// <summary>Keeps each sparse model and scores its fold with root mean squared error, unless canceled.</summary>
    [OverloadResolutionPriority(-3)]
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
        => CrossValidateWithModels(plan, features, targets, split, Metrics.RootMeanSquaredError,
            null, cancellationToken);

    /// <summary>
    /// Keeps each sparse model and scores its fold with root mean squared error and options, unless canceled.
    /// </summary>
    [OverloadResolutionPriority(-1)]
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, FitOptions? options,
        CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
        => CrossValidateWithModels(plan, features, targets, split, Metrics.RootMeanSquaredError,
            options, cancellationToken);

    /// <summary>Keeps each sparse model and scores its fold with the specified metric.</summary>
    [OverloadResolutionPriority(-3)]
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, RegressionMetric metric)
        where TModel : ISparseRegressionModel
        => CrossValidateWithModels(plan, features, targets, split, metric, null, default);

    /// <summary>Keeps each sparse model and scores its fold with the specified metric and options.</summary>
    [OverloadResolutionPriority(-2)]
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, RegressionMetric metric,
        FitOptions? options)
        where TModel : ISparseRegressionModel
        => CrossValidateWithModels(plan, features, targets, split, metric, options, default);

    /// <summary>Keeps each sparse model and scores its fold with the specified metric, unless canceled.</summary>
    [OverloadResolutionPriority(-3)]
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, RegressionMetric metric,
        CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
        => CrossValidateWithModels(plan, features, targets, split, metric, null, cancellationToken);
}
