// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>Starts a regression pipeline for sparse features, with a transformation fitted on each training partition.
/// </summary>
public sealed class SparsePipeline
{
    private readonly SparseScaler _scaler;

    private SparsePipeline(SparseScaler scaler) => _scaler = scaler;

    /// <summary>Configures the scaling step.</summary>
    public static SparsePipeline Start(SparseScaler transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        return new SparsePipeline(transform);
    }

    /// <summary>Uses the scaled features to fit the final estimator.</summary>
    public SparseRegressionPipeline<TModel> Then<TModel>(ISparseRegressor<TModel> regressor)
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(regressor);
        return new SparseRegressionPipeline<TModel>(_scaler, regressor);
    }
}

/// <summary>Fits column scales and a regressor together on the same sparse training rows.</summary>
public sealed class SparseRegressionPipeline<TModel> : ISparseRegressor<FittedSparsePipeline<TModel>>
    where TModel : ISparseRegressionModel
{
    private readonly SparseScaler _scaler;
    private readonly ISparseRegressor<TModel> _regressor;

    internal SparseRegressionPipeline(SparseScaler scaler, ISparseRegressor<TModel> regressor)
    {
        _scaler = scaler;
        _regressor = regressor;
    }

    /// <summary>Learns the scales, then fits the regressor to the scaled rows. Inputs are borrowed.</summary>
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
        return new FittedSparsePipeline<TModel>(scaler, model);
    }
}

/// <summary>Fitted column scales and the predictor trained on the scaled features.</summary>
public sealed class FittedSparsePipeline<TModel> : ISparseRegressionModel where TModel : ISparseRegressionModel
{
    internal FittedSparsePipeline(FittedSparseScaler scaler, TModel model)
    {
        Scaler = scaler;
        Model = model;
    }

    /// <summary>Scales learned on the training partition.</summary>
    public FittedSparseScaler Scaler { get; }

    /// <summary>The fitted predictor. Its coefficients refer to scaled features, and so does any error bound.</summary>
    public TModel Model { get; }

    /// <inheritdoc/>
    public int FeatureCount => Scaler.FeatureCount;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, or a
    /// value is not finite.</exception>
    /// <exception cref="OverflowException">A scaled value is outside the finite double range.</exception>
    public double[] Predict(SparseMatrix<double> features) => Model.Predict(Scaler.Transform(features));

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, the
    /// destination has the wrong length, or a value is not finite.</exception>
    /// <exception cref="OverflowException">A scaled value is outside the finite double range.</exception>
    public void PredictInto(SparseMatrix<double> features, Span<double> destination)
    {
        ArgumentNullException.ThrowIfNull(features);
        if (features.RowCount != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per row.", nameof(destination));
        }

        Model.PredictInto(Scaler.Transform(features), destination);
    }
}
