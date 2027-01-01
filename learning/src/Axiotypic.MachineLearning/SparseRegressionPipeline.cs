// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>Fits column scales and a regressor together on the same sparse training rows.</summary>
public sealed class SparseRegressionPipeline<TModel> : ISparseRegressor<FittedSparsePipeline<TModel>>,
    IWeightCheck
    where TModel : ISparseRegressionModel
{
    private readonly SparseScaler _scaler;
    private readonly ISparseRegressor<TModel> _regressor;

    object IWeightCheck.Step => _scaler;

    internal SparseRegressionPipeline(SparseScaler scaler, ISparseRegressor<TModel> regressor)
    {
        _scaler = scaler;
        _regressor = regressor;
    }

    /// <summary>Learns the scales, then fits the regressor to the scaled rows. Inputs are borrowed.</summary>
    /// <param name="features">A nonempty sparse matrix with one row per observation and one column per feature.</param>
    /// <param name="targets">One finite observed value per row, in input order.</param>
    /// <param name="options">Seed and worker limit for the fit, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the fit.</param>
    /// <returns>A fitted predictor for rows with the same features.</returns>
    /// <exception cref="ArgumentException">There are no rows or no columns, the number of targets differs from the
    /// number of rows, or a value is not finite.</exception>
    /// <exception cref="OverflowException">A column varies, but its scale is below the smallest normal double.</exception>
    public FittedSparsePipeline<TModel> Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets,
        FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        cancellationToken.ThrowIfCancellationRequested();
        var run = FitOptions.Resolve(options);
        SparseData.ValidateTraining(features, targets);
        var scaler = _scaler.FitValidated(features);
        var scaled = scaler.TransformValidated(features);
        cancellationToken.ThrowIfCancellationRequested();
        var model = _regressor.Fit(scaled, targets, run, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return new FittedSparsePipeline<TModel>(scaler, model);
    }
}
