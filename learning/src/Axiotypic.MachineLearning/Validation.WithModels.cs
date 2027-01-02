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
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score, plus each fold's fitted
    /// model.</returns>
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(IRegressor<TModel> plan,
        Tensor<double> features, double[] targets, ValidationSplit split)
        where TModel : IRegressionModel
        => (CrossValidationResult<TModel>)Validate(plan, features, targets, split, DefaultScoring, null,
            keepModels: true, default);

    /// <summary>Keeps each model and scores its fold with root mean squared error and options.</summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score, plus each fold's fitted
    /// model.</returns>
    [OverloadResolutionPriority(1)]
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(IRegressor<TModel> plan,
        Tensor<double> features, double[] targets, ValidationSplit split, FitOptions? options)
        where TModel : IRegressionModel
        => (CrossValidationResult<TModel>)Validate(plan, features, targets, split, DefaultScoring, options,
            keepModels: true, default);

    /// <summary>Keeps each model and scores its fold with root mean squared error, unless canceled.</summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score, plus each fold's fitted
    /// model.</returns>
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(IRegressor<TModel> plan,
        Tensor<double> features, double[] targets, ValidationSplit split, CancellationToken cancellationToken)
        where TModel : IRegressionModel
        => (CrossValidationResult<TModel>)Validate(plan, features, targets, split, DefaultScoring, null,
            keepModels: true, cancellationToken);

    /// <summary>
    /// Keeps each model and scores its fold with root mean squared error and options, unless canceled.
    /// </summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score, plus each fold's fitted
    /// model.</returns>
    [OverloadResolutionPriority(2)]
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(IRegressor<TModel> plan,
        Tensor<double> features, double[] targets, ValidationSplit split, FitOptions? options,
        CancellationToken cancellationToken)
        where TModel : IRegressionModel
        => (CrossValidationResult<TModel>)Validate(plan, features, targets, split, DefaultScoring, options,
            keepModels: true, cancellationToken);

    /// <summary>Keeps each model and scores its fold with the specified metric.</summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="metric">Scores observed and predicted values in matching order.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score, plus each fold's fitted
    /// model.</returns>
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(IRegressor<TModel> plan,
        Tensor<double> features, double[] targets, ValidationSplit split, RegressionMetric metric)
        where TModel : IRegressionModel
        => CrossValidateWithModels(plan, features, targets, split, metric, null, default);

    /// <summary>Keeps each model and scores its fold with the specified metric and options.</summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="metric">Scores observed and predicted values in matching order.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score, plus each fold's fitted
    /// model.</returns>
    [OverloadResolutionPriority(1)]
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(IRegressor<TModel> plan,
        Tensor<double> features, double[] targets, ValidationSplit split, RegressionMetric metric, FitOptions? options)
        where TModel : IRegressionModel
        => CrossValidateWithModels(plan, features, targets, split, metric, options, default);

    /// <summary>Keeps each model and scores its fold with the specified metric, unless canceled.</summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">Feature matrix with observations in rows and features in columns.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="metric">Scores observed and predicted values in matching order.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score, plus each fold's fitted
    /// model.</returns>
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(IRegressor<TModel> plan,
        Tensor<double> features, double[] targets, ValidationSplit split, RegressionMetric metric,
        CancellationToken cancellationToken)
        where TModel : IRegressionModel
        => CrossValidateWithModels(plan, features, targets, split, metric, null, cancellationToken);

    /// <summary>Keeps each sparse model and scores its fold with root mean squared error.</summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score, plus each fold's fitted
    /// model.</returns>
    [OverloadResolutionPriority(-3)]
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split)
        where TModel : ISparseRegressionModel
        => (CrossValidationResult<TModel>)Validate(plan, features, targets, split, DefaultScoring, null,
            keepModels: true, default);

    /// <summary>Keeps each sparse model and scores its fold with root mean squared error and options.</summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score, plus each fold's fitted
    /// model.</returns>
    [OverloadResolutionPriority(-2)]
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, FitOptions? options)
        where TModel : ISparseRegressionModel
        => (CrossValidationResult<TModel>)Validate(plan, features, targets, split, DefaultScoring, options,
            keepModels: true, default);

    /// <summary>Keeps each sparse model and scores its fold with root mean squared error, unless canceled.</summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score, plus each fold's fitted
    /// model.</returns>
    [OverloadResolutionPriority(-3)]
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
        => (CrossValidationResult<TModel>)Validate(plan, features, targets, split, DefaultScoring, null,
            keepModels: true, cancellationToken);

    /// <summary>
    /// Keeps each sparse model and scores its fold with root mean squared error and options, unless canceled.
    /// </summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score, plus each fold's fitted
    /// model.</returns>
    [OverloadResolutionPriority(-1)]
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, FitOptions? options,
        CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
        => (CrossValidationResult<TModel>)Validate(plan, features, targets, split, DefaultScoring, options,
            keepModels: true, cancellationToken);

    /// <summary>Keeps each sparse model and scores its fold with the specified metric.</summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="metric">Scores observed and predicted values in matching order.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score, plus each fold's fitted
    /// model.</returns>
    [OverloadResolutionPriority(-3)]
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, RegressionMetric metric)
        where TModel : ISparseRegressionModel
        => CrossValidateWithModels(plan, features, targets, split, metric, null, default);

    /// <summary>Keeps each sparse model and scores its fold with the specified metric and options.</summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="metric">Scores observed and predicted values in matching order.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score, plus each fold's fitted
    /// model.</returns>
    [OverloadResolutionPriority(-2)]
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, RegressionMetric metric,
        FitOptions? options)
        where TModel : ISparseRegressionModel
        => CrossValidateWithModels(plan, features, targets, split, metric, options, default);

    /// <summary>Keeps each sparse model and scores its fold with the specified metric, unless canceled.</summary>
    /// <typeparam name="TModel">Type of fitted predictor.</typeparam>
    /// <param name="plan">Regressor or pipeline to fit separately on each training set.</param>
    /// <param name="features">One sparse row per observation. Unstored entries are zero.</param>
    /// <param name="targets">One finite target per row, in source order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="metric">Scores observed and predicted values in matching order.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score, plus each fold's fitted
    /// model.</returns>
    [OverloadResolutionPriority(-3)]
    public static CrossValidationResult<TModel> CrossValidateWithModels<TModel>(ISparseRegressor<TModel> plan,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, RegressionMetric metric,
        CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
        => CrossValidateWithModels(plan, features, targets, split, metric, null, cancellationToken);
}
