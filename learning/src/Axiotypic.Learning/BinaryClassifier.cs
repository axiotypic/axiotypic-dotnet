// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Learning;

/// <summary>Validates dense training data before fitting a classifier for two labels.</summary>
/// <typeparam name="TModel">Type of the fitted classifier.</typeparam>
public abstract class BinaryClassifier<TModel> : IWeightedBinaryClassifier<TModel> where TModel : IBinaryClassificationModel
{
    /// <summary>Records the two labels and the rule that picks one.</summary>
    /// <param name="labelRule">The rule, or null for the labels 1 and 0 and a threshold of 0.5.</param>
    protected BinaryClassifier(LabelRule? labelRule = null) => LabelRule = labelRule ?? new LabelRule();

    /// <inheritdoc/>
    public virtual bool AcceptsMissingFeatures => false;

    /// <summary>Whether this plan can use row weights. The default is false.</summary>
    /// <remarks>To support them, override this and <see cref="FitWeightedCore"/>.</remarks>
    public virtual bool AcceptsWeights => false;

    // A pipeline names its last step when it refuses weights.
    internal virtual object Last => this;

    /// <inheritdoc/>
    public LabelRule LabelRule { get; }

    /// <inheritdoc/>
    public TModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        return FitSpan(features.AsReadOnlyTensorSpan(), targets, options, cancellationToken);
    }

    /// <summary>Fits from a borrowed, possibly strided matrix and a span of labels.</summary>
    /// <exception cref="ArgumentException">The data have the wrong shape, a feature is not valid, a target is not one of
    /// the two labels, or all the targets have the same label.</exception>
    public TModel FitSpan(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var run = FitOptions.Resolve(options);
        DenseData.TrainingShape(features.Lengths, targets.Length);
        DenseData.CheckFeatures(features, acceptsMissingFeatures: AcceptsMissingFeatures);
        var model = FitCore(features, BinaryTargets.EncodeTraining(LabelRule, targets), run, cancellationToken);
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

    /// <summary>Fits from a borrowed, possibly strided matrix and spans of labels and weights.</summary>
    /// <remarks>Every row must be valid. Only rows with positive weight count toward the two required labels.</remarks>
    /// <exception cref="ArgumentException">The shape, a feature, a label or a weight is invalid, or a label has no
    /// weight.</exception>
    /// <exception cref="NotSupportedException"><see cref="AcceptsWeights"/> is false.</exception>
    public TModel FitWeightedSpan(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        ReadOnlySpan<double> weights, FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!AcceptsWeights)
        {
            throw RowWeights.ClassifierNotSupported(Last);
        }

        var run = FitOptions.Resolve(options);
        DenseData.TrainingShape(features.Lengths, targets.Length);
        DenseData.CheckFeatures(features, acceptsMissingFeatures: AcceptsMissingFeatures);
        RowWeights.Check(weights, targets.Length);
        var rows = RowWeights.FindPositive(weights);
        var encoded = BinaryTargets.EncodeTraining(LabelRule, targets, rows);
        if (rows is null)
        {
            return FitPositive(features, encoded, weights, run, cancellationToken);
        }

        var values = DenseData.CopyRows(features, rows, cancellationToken);
        return FitPositive(new ReadOnlyTensorSpan<double>(values, [rows.Length, features.Lengths[1]]), encoded,
            RowWeights.Select(weights, rows), run, cancellationToken);
    }

    private TModel FitPositive(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
    {
        var model = weights.ContainsAnyExcept(1)
            ? FitWeightedCore(features, targets, weights, options, cancellationToken)
            : FitCore(features, targets, options, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return model;
    }

    /// <summary>Copies numeric inputs to double precision with checked conversion. Values can round.</summary>
    /// <exception cref="ArgumentException">The data have the wrong shape, a feature is not valid, a target is not one of
    /// the two labels, or all the targets have the same label.</exception>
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

    /// <summary>Fits checked features. Copy any state needed after this call returns.</summary>
    /// <param name="features">At least two rows of features.</param>
    /// <param name="targets">One value per row, which is 1 for the positive label and 0 for the negative label. Both
    /// occur.</param>
    /// <param name="options">The settings of this run, with a seed.</param>
    /// <param name="cancellationToken">Cancels the fit.</param>
    protected abstract TModel FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        FitOptions options, CancellationToken cancellationToken);

    /// <summary>Fits checked features and labels encoded as 1 and 0, both present, with strictly positive weights.
    /// If all remaining weights are 1, <see cref="FitCore"/> is called instead. Copy any state needed after this call
    /// returns.</summary>
    protected virtual TModel FitWeightedCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
        => throw RowWeights.ClassifierNotSupported(this);
}
