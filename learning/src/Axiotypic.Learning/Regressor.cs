// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Learning;

/// <summary>An estimator that can be fitted independently on each training partition.</summary>
/// <typeparam name="TModel">Type of the fitted predictor.</typeparam>
public interface IRegressor<out TModel> where TModel : IRegressionModel
{
    /// <summary>Whether the plan and its fitted model accept NaN for a missing feature. The default is false.</summary>
    /// <remarks>Every step of a pipeline must accept NaN. Infinities and nonfinite targets are always invalid.</remarks>
    bool AcceptsMissingFeatures => false;

    /// <summary>Fits a fresh model from rows of features and one target per row. Inputs are borrowed.</summary>
    TModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
        CancellationToken cancellationToken = default);
}

/// <summary>Validates dense training data before fitting a regression model.</summary>
/// <typeparam name="TModel">Type of the fitted predictor.</typeparam>
public abstract class Regressor<TModel> : IRegressor<TModel> where TModel : IRegressionModel
{
    /// <inheritdoc/>
    public virtual bool AcceptsMissingFeatures => false;

    /// <inheritdoc/>
    public TModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        return FitSpan(features.AsReadOnlyTensorSpan(), targets, options, cancellationToken);
    }

    /// <summary>Fits from a borrowed, possibly strided matrix and a span of target values.</summary>
    public TModel FitSpan(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var run = FitOptions.Resolve(options);
        DenseData.ValidateTraining(features, targets, AcceptsMissingFeatures);
        var model = FitCore(features, targets, run, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return model;
    }

    /// <summary>Copies numeric inputs to double precision with checked conversion. Values can round.</summary>
    public TModel FitNumeric<TFeature, TTarget>(Tensor<TFeature> features, TTarget[] targets,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TFeature : struct, INumberBase<TFeature> where TTarget : struct, INumberBase<TTarget>
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        cancellationToken.ThrowIfCancellationRequested();
        var run = FitOptions.Resolve(options);
        var (x, y) = DenseData.ConvertTraining(features, targets, cancellationToken);
        return FitSpan(x.AsReadOnlyTensorSpan(features.Lengths), y, run, cancellationToken);
    }

    /// <summary>Fits checked features and finite targets. Copy any state needed after this call returns.</summary>
    protected abstract TModel FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        FitOptions options, CancellationToken cancellationToken);
}
