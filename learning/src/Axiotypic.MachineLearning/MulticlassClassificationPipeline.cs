// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>Fits standardization and a classifier for several declared classes together on the same training
/// rows.</summary>
/// <remarks>The fit throws <see cref="InvalidOperationException"/> if the classifier returns a model with
/// different classes or a different class order.</remarks>
/// <typeparam name="TModel">Type of fitted classifier.</typeparam>
public sealed class MulticlassClassificationPipeline<TModel>
    : MulticlassClassifier<FittedMulticlassClassificationPipeline<TModel>>, IWeightCheck
    where TModel : IMulticlassClassificationModel
{
    private readonly Standardizer _standardizer;
    private readonly IMulticlassClassifier<TModel> _classifier;

    internal MulticlassClassificationPipeline(Standardizer standardizer, IMulticlassClassifier<TModel> classifier)
        : base(classifier.Classes)
    {
        _standardizer = standardizer;
        _classifier = classifier;
    }

    object IWeightCheck.Step => _classifier;

    /// <summary>Whether the final classifier can use row weights. Standardization always can.</summary>
    public override bool AcceptsWeights => _classifier is IWeightedMulticlassClassifier<TModel> { AcceptsWeights: true };

    /// <inheritdoc/>
    protected override FittedMulticlassClassificationPipeline<TModel> FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<int> targets, FitOptions options, CancellationToken cancellationToken)
        => FitPipeline(features, targets, [], options, cancellationToken);

    /// <inheritdoc/>
    protected override FittedMulticlassClassificationPipeline<TModel> FitWeightedCore(
        in ReadOnlyTensorSpan<double> features, ReadOnlySpan<int> targets, ReadOnlySpan<double> weights,
        FitOptions options, CancellationToken cancellationToken)
        => FitPipeline(features, targets, weights, options, cancellationToken);

    private FittedMulticlassClassificationPipeline<TModel> FitPipeline(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<int> targets, ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
    {
        var (transform, data) = _standardizer.FitAndTransformValidated(features, weights, cancellationToken);

        // The classifier takes labels, not positions.
        var labels = new string[targets.Length];
        for (var i = 0; i < labels.Length; i++)
        {
            labels[i] = Classes.Labels[targets[i]];
        }

        var transformed = Tensor.Create(data, features.Lengths);
        var model = weights.IsEmpty
            ? _classifier.Fit(transformed, labels, options, cancellationToken)
            : ((IWeightedMulticlassClassifier<TModel>)_classifier).FitWeighted(transformed, labels, weights.ToArray(),
                options, cancellationToken);
        Validation.CheckClasses(Classes, model.Classes);
        return new FittedMulticlassClassificationPipeline<TModel>(transform, model);
    }
}
