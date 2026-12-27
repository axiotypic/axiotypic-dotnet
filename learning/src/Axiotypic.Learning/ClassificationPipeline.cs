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

    /// <inheritdoc/>
    protected override FittedClassificationPipeline<TModel> FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, FitOptions options, CancellationToken cancellationToken)
    {
        var transform = _standardizer.FitValidated(features, []);
        cancellationToken.ThrowIfCancellationRequested();
        var data = new double[checked(targets.Length * transform.FeatureCount)];
        transform.TransformValidated(features, data);

        // The classifier expects its own two labels, not 1 and 0.
        var labels = new double[targets.Length];
        for (var i = 0; i < labels.Length; i++)
        {
            labels[i] = targets[i] == 1 ? LabelRule.PositiveLabel : LabelRule.NegativeLabel;
        }

        var model = _classifier.Fit(Tensor.Create(data, features.Lengths), labels, options, cancellationToken);
        return new FittedClassificationPipeline<TModel>(transform, model);
    }
}
