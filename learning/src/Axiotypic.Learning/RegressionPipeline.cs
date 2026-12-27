// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Learning;

/// <summary>Fits standardization and a regressor together on the same training rows.</summary>
public sealed class RegressionPipeline<TModel> : Regressor<FittedPipeline<TModel>>,
    IRowSubsetRegressor<FittedPipeline<TModel>> where TModel : IRegressionModel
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
        var (transform, data) = Standardize(features, [], cancellationToken);
        var model = _regressor is Regressor<TModel> estimator
            ? estimator.FitSpan(data.AsReadOnlyTensorSpan(features.Lengths), targets, options, cancellationToken)
            : _regressor.Fit(Tensor.Create(data, features.Lengths), targets.ToArray(), options, cancellationToken);
        return new FittedPipeline<TModel>(transform, model);
    }

    internal override object Last => _regressor is Regressor<TModel> estimator ? estimator.Last : _regressor;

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
        var (transform, data) = Standardize(features, weights, cancellationToken);
        var model = _regressor is Regressor<TModel> estimator
            ? estimator.FitWeightedSpan(data.AsReadOnlyTensorSpan(features.Lengths), targets, weights, options, cancellationToken)
            : ((IWeightedRegressor<TModel>)_regressor).FitWeighted(Tensor.Create(data, features.Lengths), targets.ToArray(),
                weights.ToArray(), options, cancellationToken);
        return new FittedPipeline<TModel>(transform, model);
    }

    private (FittedStandardizer Transform, double[] Data) Standardize(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> weights, CancellationToken cancellationToken)
    {
        var transform = _standardizer.FitValidated(features, weights);
        cancellationToken.ThrowIfCancellationRequested();
        var data = new double[checked((int)features.FlattenedLength)];
        transform.TransformValidated(features, data);
        return (transform, data);
    }
}
