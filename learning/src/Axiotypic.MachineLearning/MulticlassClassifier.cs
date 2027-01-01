// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>Validates dense training data before fitting a classifier for several declared classes.</summary>
/// <remarks>
/// A derived class gets the position of each row's class instead of its label. Every declared class occurs, so a fitted
/// model can always keep one probability column per class.
/// </remarks>
/// <typeparam name="TModel">Type of the fitted classifier.</typeparam>
public abstract class MulticlassClassifier<TModel> : IWeightedMulticlassClassifier<TModel>
    where TModel : IMulticlassClassificationModel
{
    /// <summary>Records the classes and their order.</summary>
    /// <param name="classes">The classes that the targets can have.</param>
    protected MulticlassClassifier(ClassLabels classes)
    {
        ArgumentNullException.ThrowIfNull(classes);
        Classes = classes;
    }

    /// <inheritdoc/>
    public virtual bool AcceptsMissingFeatures => false;

    /// <summary>Whether this plan can use row weights. The default is false.</summary>
    /// <remarks>To support them, override this and <see cref="FitWeightedCore"/>.</remarks>
    public virtual bool AcceptsWeights => false;

    /// <inheritdoc/>
    public ClassLabels Classes { get; }

    /// <inheritdoc/>
    public TModel Fit(Tensor<double> features, string[] targets, FitOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        return FitSpan(features.AsReadOnlyTensorSpan(), targets, options, cancellationToken);
    }

    /// <summary>Fits from a borrowed, possibly strided matrix and a span of labels.</summary>
    /// <param name="features">A nonempty matrix with one row per observation and one column per feature.</param>
    /// <param name="targets">One declared label per row. Every declared class must occur.</param>
    /// <param name="options">Seed and worker limit for the fit, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the fit.</param>
    /// <returns>A fitted classifier with the same classes in the same order.</returns>
    /// <exception cref="ArgumentException">The data have the wrong shape, a feature is not valid, a target is not one
    /// of the declared classes, or a declared class has no row.</exception>
    public TModel FitSpan(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<string> targets,
        FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var run = FitOptions.Resolve(options);
        DenseData.TrainingShape(features.Lengths, targets.Length);
        DenseData.CheckFeatures(features, acceptsMissingFeatures: AcceptsMissingFeatures);
        var model = FitCore(features, MulticlassTargets.EncodeTraining(Classes, targets), run, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return model;
    }

    /// <inheritdoc/>
    public TModel FitWeighted(Tensor<double> features, string[] targets, double[] weights, FitOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(weights);
        return FitWeightedSpan(features.AsReadOnlyTensorSpan(), targets, weights, options, cancellationToken);
    }

    /// <summary>Fits from a borrowed, possibly strided matrix and spans of labels and weights.</summary>
    /// <remarks>Every row must be valid. Only rows with positive weight count toward the required classes.</remarks>
    /// <param name="features">A nonempty matrix with one row per observation and one column per feature.</param>
    /// <param name="targets">One declared label per row. Every declared class must occur among rows with positive
    /// weight.</param>
    /// <param name="weights">One finite, nonnegative weight per row, with at least one positive weight.</param>
    /// <param name="options">Seed and worker limit for the fit, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the fit.</param>
    /// <returns>A fitted classifier with the same classes in the same order.</returns>
    /// <exception cref="ArgumentException">The shape, a feature, a label or a weight is invalid, or a class has no
    /// weight.</exception>
    /// <exception cref="NotSupportedException"><see cref="AcceptsWeights"/> is false.</exception>
    public TModel FitWeightedSpan(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<string> targets,
        ReadOnlySpan<double> weights, FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!AcceptsWeights)
        {
            throw RowWeights.ClassifierNotSupported(this);
        }

        var run = FitOptions.Resolve(options);
        DenseData.TrainingShape(features.Lengths, targets.Length);
        DenseData.CheckFeatures(features, acceptsMissingFeatures: AcceptsMissingFeatures);
        RowWeights.Check(weights, targets.Length);
        var rows = RowWeights.FindPositive(weights);
        var encoded = MulticlassTargets.EncodeTraining(Classes, targets, rows);
        if (rows is null)
        {
            return FitResolved(features, encoded, weights, run, cancellationToken);
        }

        if (KeepsRowsWithoutWeight)
        {
            return FitResolved(features, Classes.EncodeTargets(targets), weights, run, cancellationToken);
        }

        var values = DenseData.CopyRows(features, rows, cancellationToken);
        return FitResolved(new ReadOnlyTensorSpan<double>(values, [rows.Length, features.Lengths[1]]), encoded,
            RowWeights.Select(weights, rows), run, cancellationToken);
    }

    // Whether FitWeightedCore also gets the rows with a weight of 0. A plan that passes its rows on to another one needs
    // them, because that one can choose its held-out rows by position.
    private protected virtual bool KeepsRowsWithoutWeight => false;

    private TModel FitResolved(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<int> targets,
        ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
    {
        var model = weights.ContainsAnyExcept(1)
            ? FitWeightedCore(features, targets, weights, options, cancellationToken)
            : FitCore(features, targets, options, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return model;
    }

    /// <summary>Copies numeric features to double precision with checked conversion. Values can round.</summary>
    /// <typeparam name="TFeature">Numeric type of the feature values.</typeparam>
    /// <param name="features">A nonempty matrix with one row per observation and one column per feature.</param>
    /// <param name="targets">One declared label per row. Every declared class must occur.</param>
    /// <param name="options">Seed and worker limit for the fit, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the fit.</param>
    /// <returns>A fitted classifier with the same classes in the same order.</returns>
    /// <exception cref="ArgumentException">The data have the wrong shape, a feature cannot be converted to a finite
    /// double, a missing feature is not supported, a target is not one of the declared classes, or a declared class has
    /// no row.</exception>
    public TModel FitNumeric<TFeature>(Tensor<TFeature> features, string[] targets, FitOptions? options = null,
        CancellationToken cancellationToken = default) where TFeature : struct, INumberBase<TFeature>
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        cancellationToken.ThrowIfCancellationRequested();
        var run = FitOptions.Resolve(options);
        var (rows, columns) = DenseData.TrainingShape(features.Lengths, targets.Length);
        // FitSpan checks whether the plan accepts missing features.
        var values = NumericInput.Features(features.AsReadOnlyTensorSpan(), rows, columns, acceptsMissingFeatures: true,
            cancellationToken);
        return FitSpan(values.AsReadOnlyTensorSpan(features.Lengths), targets, run, cancellationToken);
    }

    /// <summary>Fits checked features. Copy any state needed after this call returns.</summary>
    /// <param name="features">At least two rows of features.</param>
    /// <param name="targets">The zero-based position of each row's class in <see cref="Classes"/>. Every position
    /// occurs.</param>
    /// <param name="options">The settings of this run, with a seed.</param>
    /// <param name="cancellationToken">Cancels the fit.</param>
    protected abstract TModel FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<int> targets,
        FitOptions options, CancellationToken cancellationToken);

    /// <summary>Fits checked features and class positions with strictly positive weights. If all remaining weights are
    /// 1, <see cref="FitCore"/> is called instead. Copy any state needed after this call returns.</summary>
    /// <param name="features">A nonempty matrix with one row per observation and one column per feature.</param>
    /// <param name="targets">The zero-based position of each row's class in <see cref="Classes"/>. Every position
    /// occurs.</param>
    /// <param name="weights">One strictly positive training weight per remaining row.</param>
    /// <param name="options">Settings resolved for this fit.</param>
    /// <param name="cancellationToken">Requests cancellation of the fit.</param>
    /// <returns>A fitted classifier with the same classes in the same order.</returns>
    protected virtual TModel FitWeightedCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<int> targets,
        ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
        => throw RowWeights.ClassifierNotSupported(this);
}
