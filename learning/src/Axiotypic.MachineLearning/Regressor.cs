// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>Validates dense training data before fitting a regression model.</summary>
/// <typeparam name="TModel">Type of the fitted predictor.</typeparam>
public abstract class Regressor<TModel> : IWeightedRegressor<TModel> where TModel : IRegressionModel
{
    /// <inheritdoc/>
    public virtual bool AcceptsMissingFeatures => false;

    /// <summary>Whether this plan can use row weights. The default is false.</summary>
    /// <remarks>To support them, override this and <see cref="FitWeightedCore"/>.</remarks>
    public virtual bool AcceptsWeights => false;

    /// <inheritdoc/>
    public TModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        return FitSpan(features.AsReadOnlyTensorSpan(), targets, options, cancellationToken);
    }

    /// <summary>Fits from a borrowed, possibly strided matrix and a span of target values.</summary>
    /// <param name="features">A nonempty matrix with one row per observation and one column per feature.</param>
    /// <param name="targets">One finite observed value per row, in input order.</param>
    /// <param name="options">Seed and worker limit for the fit, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the fit.</param>
    /// <returns>A fitted predictor for rows with the same features.</returns>
    /// <exception cref="ArgumentException">The data have the wrong shape, or a feature or target is not
    /// valid.</exception>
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
    /// <param name="features">A nonempty matrix with one row per observation and one column per feature.</param>
    /// <param name="targets">One finite observed value per row, in input order.</param>
    /// <param name="weights">One finite, nonnegative weight per row, with at least one positive weight.</param>
    /// <param name="options">Seed and worker limit for the fit, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the fit.</param>
    /// <returns>A fitted predictor for rows with the same features.</returns>
    /// <exception cref="NotSupportedException"><see cref="AcceptsWeights"/> is false.</exception>
    /// <exception cref="ArgumentException">The data have the wrong shape, or a feature, target or weight is not
    /// valid.</exception>
    public TModel FitWeightedSpan(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        ReadOnlySpan<double> weights, FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!AcceptsWeights)
        {
            throw RowWeights.NotSupported(this);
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
    /// <typeparam name="TFeature">Numeric type of the feature values.</typeparam>
    /// <typeparam name="TTarget">Numeric type of the observed outcomes.</typeparam>
    /// <param name="features">A nonempty matrix with one row per observation and one column per feature.</param>
    /// <param name="targets">One finite observed value per row, in input order.</param>
    /// <param name="options">Seed and worker limit for the fit, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the fit.</param>
    /// <returns>A fitted predictor for rows with the same features.</returns>
    /// <exception cref="ArgumentException">The data have the wrong shape, a feature or target cannot be converted
    /// to a finite double, or a feature is missing and the plan does not accept it.</exception>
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
    /// <param name="features">A nonempty matrix with one row per observation and one column per feature.</param>
    /// <param name="targets">One finite observed value per row, in input order.</param>
    /// <param name="options">Settings resolved for this fit.</param>
    /// <param name="cancellationToken">Requests cancellation of the fit.</param>
    /// <returns>A fitted predictor for rows with the same features.</returns>
    protected abstract TModel FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        FitOptions options, CancellationToken cancellationToken);

    /// <summary>
    /// Fits checked features and finite targets with weights that are all above 0. Rows with weight 0 are already left
    /// out. If all the other weights are 1, <see cref="FitCore"/> is called instead. Copy any state needed after this call
    /// returns.
    /// </summary>
    /// <param name="features">A nonempty matrix with one row per observation and one column per feature.</param>
    /// <param name="targets">One finite observed value per row, in input order.</param>
    /// <param name="weights">One strictly positive training weight per remaining row.</param>
    /// <param name="options">Settings resolved for this fit.</param>
    /// <param name="cancellationToken">Requests cancellation of the fit.</param>
    /// <returns>A fitted predictor for rows with the same features.</returns>
    protected virtual TModel FitWeightedCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
        => throw RowWeights.NotSupported(this);
}
