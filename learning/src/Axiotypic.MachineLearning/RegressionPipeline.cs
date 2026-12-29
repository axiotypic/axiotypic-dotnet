// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>Fits standardization and a regressor together on the same training rows.</summary>
public sealed class RegressionPipeline<TModel> : Regressor<FittedPipeline<TModel>>,
    IRowSubsetRegressor<FittedPipeline<TModel>>, IWeightCheck
    where TModel : IRegressionModel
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
        var (transform, data) = _standardizer.FitAndTransformValidated(features, [], cancellationToken);
        var model = _regressor is Regressor<TModel> estimator
            ? estimator.FitSpan(data.AsReadOnlyTensorSpan(features.Lengths), targets, options, cancellationToken)
            : _regressor.Fit(Tensor.Create(data, features.Lengths), targets.ToArray(), options, cancellationToken);
        return new FittedPipeline<TModel>(transform, model);
    }

    object IWeightCheck.Step => _regressor;

    IRegressor<FittedPipeline<TModel>> IRowSubsetRegressor<FittedPipeline<TModel>>.ForRows(int sourceCount, int[] rows) =>
        _regressor is IRowSubsetRegressor<TModel> subset
            ? new RegressionPipeline<TModel>(_standardizer, subset.ForRows(sourceCount, rows))
            : this;

    /// <summary>Whether the final regressor can use row weights. Standardization always can.</summary>
    public override bool AcceptsWeights => _regressor is IWeightedRegressor<TModel> { AcceptsWeights: true };

    /// <inheritdoc/>
    protected override FittedPipeline<TModel> FitWeightedCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
    {
        // The caller has checked AcceptsWeights.
        var (transform, data) = _standardizer.FitAndTransformValidated(features, weights, cancellationToken);
        var model = _regressor is Regressor<TModel> estimator
            ? estimator.FitWeightedSpan(data.AsReadOnlyTensorSpan(features.Lengths), targets, weights, options, cancellationToken)
            : ((IWeightedRegressor<TModel>)_regressor).FitWeighted(Tensor.Create(data, features.Lengths), targets.ToArray(),
                weights.ToArray(), options, cancellationToken);
        return new FittedPipeline<TModel>(transform, model);
    }
}
