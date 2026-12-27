// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Learning;

/// <summary>Fits standardization and a classifier together on the same training rows.</summary>
/// <remarks>It uses the labels and the threshold of the classifier.</remarks>
public sealed class ClassificationPipeline<TModel> : BinaryClassifier<FittedClassificationPipeline<TModel>>
    where TModel : IBinaryClassificationModel
{
    private readonly Standardizer _standardizer;
    private readonly IBinaryClassifier<TModel> _classifier;

    internal ClassificationPipeline(Standardizer standardizer, IBinaryClassifier<TModel> classifier)
        : base(classifier.LabelRule)
    {
        _standardizer = standardizer;
        _classifier = classifier;
    }

    internal override object Last => _classifier is BinaryClassifier<TModel> plan ? plan.Last : _classifier;

    /// <summary>Whether the final classifier can use row weights. Standardization always can.</summary>
    public override bool AcceptsWeights => _classifier is IWeightedBinaryClassifier<TModel> { AcceptsWeights: true };

    /// <inheritdoc/>
    protected override FittedClassificationPipeline<TModel> FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, FitOptions options, CancellationToken cancellationToken)
        => FitPipeline(features, targets, [], options, cancellationToken);

    /// <inheritdoc/>
    protected override FittedClassificationPipeline<TModel> FitWeightedCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
        => FitPipeline(features, targets, weights, options, cancellationToken);

    private FittedClassificationPipeline<TModel> FitPipeline(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
    {
        var transform = _standardizer.FitValidated(features, weights);
        cancellationToken.ThrowIfCancellationRequested();
        var data = new double[checked(targets.Length * transform.FeatureCount)];
        transform.TransformValidated(features, data);

        // The classifier expects its own two labels, not 1 and 0.
        var labels = new double[targets.Length];
        for (var i = 0; i < labels.Length; i++)
        {
            labels[i] = targets[i] == 1 ? LabelRule.PositiveLabel : LabelRule.NegativeLabel;
        }

        var transformed = Tensor.Create(data, features.Lengths);
        var model = weights.IsEmpty
            ? _classifier.Fit(transformed, labels, options, cancellationToken)
            : ((IWeightedBinaryClassifier<TModel>)_classifier).FitWeighted(transformed, labels, weights.ToArray(), options,
                cancellationToken);
        return new FittedClassificationPipeline<TModel>(transform, model);
    }
}
