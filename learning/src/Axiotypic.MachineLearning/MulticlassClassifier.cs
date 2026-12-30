// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

/// <summary>Validates dense training data before fitting a classifier for several classes.</summary>
/// <remarks>Every declared class needs a training row. With weights, it needs one with a positive weight. A model could
/// not learn the probability of a class it never saw, so the fit fails and names the class.</remarks>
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
    /// <exception cref="InvalidOperationException">The derived class returned a model with other classes, or with another
    /// order.</exception>
    public TModel Fit(Tensor<double> features, string[] targets, FitOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        cancellationToken.ThrowIfCancellationRequested();
        var run = FitOptions.Resolve(options);
        var view = features.AsReadOnlyTensorSpan();
        DenseData.TrainingShape(view.Lengths, targets.Length);
        DenseData.CheckFeatures(view, acceptsMissingFeatures: AcceptsMissingFeatures);
        var encoded = Classes.EncodeTargets(targets);
        if (Classes.FindMissing(encoded) is { } missing)
        {
            throw new ArgumentException($"No training row has the class '{MessageText.Describe(missing)}'. A classifier "
                + "needs rows of every declared class.", nameof(targets));
        }

        return FitPositive(view, encoded, [], run, cancellationToken);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The derived class returned a model with other classes, or with another
    /// order.</exception>
    public TModel FitWeighted(Tensor<double> features, string[] targets, double[] weights, FitOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(weights);
        cancellationToken.ThrowIfCancellationRequested();
        if (!AcceptsWeights)
        {
            throw RowWeights.ClassifierNotSupported(this);
        }

        var run = FitOptions.Resolve(options);
        var view = features.AsReadOnlyTensorSpan();
        DenseData.TrainingShape(view.Lengths, targets.Length);
        DenseData.CheckFeatures(view, acceptsMissingFeatures: AcceptsMissingFeatures);
        RowWeights.Check(weights, targets.Length);

        // Validate every label at its original row before leaving out rows with zero weight.
        var all = Classes.EncodeTargets(targets);
        var rows = RowWeights.FindPositive(weights);
        var encoded = rows is null ? all : Array.ConvertAll(rows, row => all[row]);
        if (Classes.FindMissing(encoded) is { } missing)
        {
            throw new ArgumentException($"No training row with positive weight has the class "
                + $"'{MessageText.Describe(missing)}'. A classifier needs rows of every declared class.", nameof(weights));
        }

        if (rows is null)
        {
            return FitPositive(view, encoded, weights, run, cancellationToken);
        }

        var values = DenseData.CopyRows(view, rows, cancellationToken);
        return FitPositive(new ReadOnlyTensorSpan<double>(values, [rows.Length, view.Lengths[1]]), encoded,
            RowWeights.Select(weights, rows), run, cancellationToken);
    }

    private TModel FitPositive(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<int> targets,
        ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
    {
        var model = weights.ContainsAnyExcept(1)
            ? FitWeightedCore(features, targets, weights, options, cancellationToken)
            : FitCore(features, targets, options, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        ModelClassesException.ThrowIfDifferent(model.Classes, Classes);
        return model;
    }

    /// <summary>Fits checked features. Copy any state needed after this call returns.</summary>
    /// <param name="features">At least one row of features for each class.</param>
    /// <param name="targets">The zero-based column in <see cref="Classes"/> of each row's label. Every column occurs.</param>
    /// <param name="options">The settings of this run, with a seed.</param>
    /// <param name="cancellationToken">Cancels the fit.</param>
    protected abstract TModel FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<int> targets,
        FitOptions options, CancellationToken cancellationToken);

    /// <summary>Fits checked features with strictly positive weights. If all remaining weights are 1,
    /// <see cref="FitCore"/> is called instead. Copy any state needed after this call returns.</summary>
    /// <param name="features">At least one row of features for each class.</param>
    /// <param name="targets">The zero-based column in <see cref="Classes"/> of each row's label. Every column occurs.</param>
    /// <param name="weights">One strictly positive training weight per remaining row.</param>
    /// <param name="options">The settings of this run, with a seed.</param>
    /// <param name="cancellationToken">Cancels the fit.</param>
    protected virtual TModel FitWeightedCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<int> targets,
        ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
        => throw RowWeights.ClassifierNotSupported(this);
}
