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

/// <summary>A regressor that can count some training rows for more or less than others.</summary>
/// <remarks>A row with weight 2 has the same effect on the fit as two copies of that row, and a row with weight 0 has
/// none.</remarks>
/// <typeparam name="TModel">Type of the fitted predictor.</typeparam>
public interface IWeightedRegressor<out TModel> : IRegressor<TModel> where TModel : IRegressionModel
{
    /// <summary>Whether this plan can use weights. The default is true.</summary>
    /// <remarks>A type that fits several steps needs every step to use them, so the answer can differ between two plans
    /// of one type.</remarks>
    bool AcceptsWeights => true;

    /// <summary>Fits a fresh model from rows of features, with one target and one weight per row. Inputs are borrowed.</summary>
    /// <param name="features">One row per observation.</param>
    /// <param name="targets">One target per row.</param>
    /// <param name="weights">One finite weight of 0 or more per row, with at least one above 0.</param>
    /// <param name="options">Settings for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the fit.</param>
    /// <exception cref="NotSupportedException"><see cref="AcceptsWeights"/> is false.</exception>
    TModel FitWeighted(Tensor<double> features, double[] targets, double[] weights, FitOptions? options = null,
        CancellationToken cancellationToken = default);
}

/// <summary>Validates dense training data before fitting a regression model.</summary>
/// <typeparam name="TModel">Type of the fitted predictor.</typeparam>
public abstract class Regressor<TModel> : IWeightedRegressor<TModel> where TModel : IRegressionModel
{
    /// <inheritdoc/>
    public virtual bool AcceptsMissingFeatures => false;

    /// <summary>Whether this plan can use row weights. The default is false.</summary>
    /// <remarks>To support them, override this and <see cref="FitWeightedCore"/>.</remarks>
    public virtual bool AcceptsWeights => false;

    // The regressor to name in an error, which a pipeline replaces with its last step.
    internal virtual object Last => this;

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

    /// <inheritdoc/>
    public TModel FitWeighted(Tensor<double> features, double[] targets, double[] weights, FitOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(weights);
        return FitWeightedSpan(features.AsReadOnlyTensorSpan(), targets, weights, options, cancellationToken);
    }

    /// <summary>Fits with weights from a borrowed, possibly strided matrix and spans of targets and weights.</summary>
    /// <remarks>Every row must be valid, including a row with weight 0.</remarks>
    /// <exception cref="NotSupportedException"><see cref="AcceptsWeights"/> is false.</exception>
    public TModel FitWeightedSpan(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        ReadOnlySpan<double> weights, FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!AcceptsWeights)
        {
            throw RowWeights.NotSupported(Last);
        }

        var run = FitOptions.Resolve(options);
        var (rows, columns) = DenseData.ValidateTraining(features, targets, AcceptsMissingFeatures);
        RowWeights.Check(weights, rows);
        if (RowWeights.FindPositive(weights) is not { } positive)
        {
            return FitPositive(features, targets, weights, run, cancellationToken);
        }

        // Leave out the rows with weight 0 here, so that no model has to allow for them.
        var values = DenseData.CopyRows(features, positive, cancellationToken);
        return FitPositive(new ReadOnlyTensorSpan<double>(values, [positive.Length, columns]),
            RowWeights.Select(targets, positive), RowWeights.Select(weights, positive), run, cancellationToken);
    }

    private TModel FitPositive(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
    {
        // Rows that all count once give the same bits as a fit without weights.
        var model = weights.ContainsAnyExcept(1)
            ? FitWeightedCore(features, targets, weights, options, cancellationToken)
            : FitCore(features, targets, options, cancellationToken);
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
        var (rows, columns) = DenseData.TrainingShape(features.Lengths, targets.Length);
        var x = new double[checked(rows * columns)];
        var y = new double[rows];
        var source = features.AsReadOnlyTensorSpan();
        var isConverted = DenseData.TryConvert(source, x, cancellationToken);
        for (var i = 0; i < rows; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var j = 0; !isConverted && j < columns; j++)
            {
                x[(i * columns) + j] = double.CreateChecked(source[i, j]);
            }

            y[i] = double.CreateChecked(targets[i]);
        }

        return FitSpan(x.AsReadOnlyTensorSpan([rows, columns]), y, run, cancellationToken);
    }

    /// <summary>Fits checked features and finite targets. Copy any state needed after this call returns.</summary>
    protected abstract TModel FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        FitOptions options, CancellationToken cancellationToken);

    /// <summary>
    /// Fits checked features and finite targets with weights that are all above 0. Rows with weight 0 are already left
    /// out. If all the other weights are 1, <see cref="FitCore"/> is called instead. Copy any state needed after this call
    /// returns.
    /// </summary>
    protected virtual TModel FitWeightedCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
        => throw RowWeights.NotSupported(this);
}
