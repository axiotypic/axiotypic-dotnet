// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Learning;

/// <summary>An estimator that can be fitted independently on each training partition.</summary>
/// <typeparam name="TModel">Type of the fitted predictor.</typeparam>
public interface IRegressor<out TModel> where TModel : IRegressionModel
{
    /// <summary>Fits a fresh model from rows of features and one target per row. Inputs are borrowed.</summary>
    TModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
        CancellationToken cancellationToken = default);
}

/// <summary>Validates dense training data before fitting a regression model.</summary>
/// <typeparam name="TModel">Type of the fitted predictor.</typeparam>
public abstract class Regressor<TModel> : IRegressor<TModel> where TModel : IRegressionModel
{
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
        DenseData.ValidateTraining(features, targets);
        var model = FitCore(features, targets, FitOptions.Resolve(options), cancellationToken);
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
        if (features.Rank != 2 || features.Lengths[0] == 0 || features.Lengths[1] == 0)
        {
            throw new ArgumentException("Expected a nonempty matrix.", nameof(features));
        }

        if (features.Lengths[0] != targets.Length)
        {
            throw new ArgumentException("Supply one target per observation.", nameof(targets));
        }

        var columns = checked((int)features.Lengths[1]);
        var x = new double[checked(targets.Length * columns)];
        var y = new double[targets.Length];
        var source = features.AsReadOnlyTensorSpan();
        for (var i = 0; i < targets.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var j = 0; j < columns; j++)
            {
                x[(i * columns) + j] = double.CreateChecked(source[i, j]);
            }
            y[i] = double.CreateChecked(targets[i]);
        }

        return FitSpan(x.AsReadOnlyTensorSpan([targets.Length, columns]), y, options, cancellationToken);
    }

    /// <summary>Fits validated finite data. Copy any state needed after this call returns.</summary>
    protected abstract TModel FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        FitOptions options, CancellationToken cancellationToken);
}
