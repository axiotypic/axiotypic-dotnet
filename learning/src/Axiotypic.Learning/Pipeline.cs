// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;

namespace Axiotypic.Learning;

/// <summary>Starts a regression pipeline with a transformation fitted on each training partition.</summary>
public sealed class Pipeline
{
    private readonly Standardizer _standardizer;

    private Pipeline(Standardizer standardizer) => _standardizer = standardizer;

    /// <summary>Configures the standardization step.</summary>
    public static Pipeline Start(Standardizer transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        return new Pipeline(transform);
    }

    /// <summary>Uses the transformed features to fit the final estimator.</summary>
    public RegressionPipeline<TModel> Then<TModel>(IRegressor<TModel> regressor) where TModel : IRegressionModel
    {
        ArgumentNullException.ThrowIfNull(regressor);
        return new RegressionPipeline<TModel>(_standardizer, regressor);
    }
}

/// <summary>Fits standardization and a regressor together on the same training rows.</summary>
public sealed class RegressionPipeline<TModel> : Regressor<FittedPipeline<TModel>> where TModel : IRegressionModel
{
    private readonly Standardizer _standardizer;
    private readonly IRegressor<TModel> _regressor;

    internal RegressionPipeline(Standardizer standardizer, IRegressor<TModel> regressor)
    {
        _standardizer = standardizer;
        _regressor = regressor;
    }

    /// <inheritdoc/>
    protected override FittedPipeline<TModel> FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, FitOptions options, CancellationToken cancellationToken)
    {
        var transform = _standardizer.FitValidated(features);
        cancellationToken.ThrowIfCancellationRequested();
        var data = new double[checked(targets.Length * transform.FeatureCount)];
        transform.TransformValidated(features, data);
        var model = _regressor is Regressor<TModel> estimator
            ? estimator.FitSpan(data.AsReadOnlyTensorSpan(features.Lengths), targets, options, cancellationToken)
            : _regressor.Fit(Tensor.Create(data, features.Lengths), targets.ToArray(), options, cancellationToken);
        return new FittedPipeline<TModel>(transform, model);
    }
}

/// <summary>A fitted transformation and the predictor trained on its output.</summary>
public sealed class FittedPipeline<TModel> : RegressionModel where TModel : IRegressionModel
{
    internal FittedPipeline(FittedStandardizer standardizer, TModel model)
        : base(standardizer.FeatureCount)
    {
        Standardizer = standardizer;
        Model = model;
    }

    /// <summary>Location and scale learned on the training partition.</summary>
    public FittedStandardizer Standardizer { get; }

    /// <summary>The fitted predictor. Its coefficients refer to standardized features.</summary>
    public TModel Model { get; }

    /// <inheritdoc/>
    protected override void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        var length = checked(destination.Length * FeatureCount);
        var data = ArrayPool<double>.Shared.Rent(length);
        try
        {
            Standardizer.TransformValidated(features, data.AsSpan(0, length));
            Model.PredictInto(data.AsReadOnlyTensorSpan(features.Lengths), destination);
        }
        finally
        {
            ArrayPool<double>.Shared.Return(data);
        }
    }
}
