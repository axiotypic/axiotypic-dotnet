// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Learning;

/// <summary>A classifier for an outcome with two labels. It can be fitted independently on each training partition.</summary>
/// <typeparam name="TModel">Type of the fitted classifier.</typeparam>
public interface IBinaryClassifier<out TModel> where TModel : IBinaryClassificationModel
{
    /// <summary>Whether the plan and its fitted model accept NaN for a missing feature. The default is false.</summary>
    /// <remarks>Infinities are always invalid, and every target must be one of the two labels.</remarks>
    bool AcceptsMissingFeatures => false;

    /// <summary>The two labels that the targets can have, and the rule that the fitted model uses to pick one.</summary>
    LabelRule LabelRule { get; }

    /// <summary>Fits a fresh model from rows of features and one label per row. Inputs are borrowed.</summary>
    /// <exception cref="ArgumentException">The data have the wrong shape, a feature is not valid, a target is not one of
    /// the two labels, or all the targets have the same label.</exception>
    TModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
        CancellationToken cancellationToken = default);
}

/// <summary>Validates dense training data before fitting a classifier for two labels.</summary>
/// <typeparam name="TModel">Type of the fitted classifier.</typeparam>
public abstract class BinaryClassifier<TModel> : IBinaryClassifier<TModel> where TModel : IBinaryClassificationModel
{
    /// <summary>Records the two labels and the rule that picks one.</summary>
    /// <param name="labelRule">The rule, or null for the labels 1 and 0 and a threshold of 0.5.</param>
    protected BinaryClassifier(LabelRule? labelRule = null) => LabelRule = labelRule ?? new LabelRule();

    /// <inheritdoc/>
    public virtual bool AcceptsMissingFeatures => false;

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
}
