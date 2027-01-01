// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>Fits one classifier with two labels for each declared class, and combines their probabilities.</summary>
/// <remarks>
/// Create a plan with <see cref="Classifiers.OneVersusRest"/>. The classifier of a class separates the rows of that
/// class from all the other rows. Each one gets the same rows, weights and settings, seed included. So each fitted
/// model is the one that the classifier would give alone.
/// </remarks>
/// <typeparam name="TModel">Type of the fitted classifier for one class.</typeparam>
public sealed class OneVersusRestClassifier<TModel> : MulticlassClassifier<OneVersusRestClassificationModel<TModel>>,
    IWeightCheck
    where TModel : IBinaryClassificationModel
{
    private readonly IBinaryClassifier<TModel> _classifier;

    internal OneVersusRestClassifier(ClassLabels classes, IBinaryClassifier<TModel> classifier) : base(classes)
    {
        ArgumentNullException.ThrowIfNull(classifier);
        if (classifier.LabelRule.Threshold != 0.5)
        {
            throw new ArgumentException("The classifier has a probability threshold of its own. One versus rest would "
                + "ignore it, because it picks the class with the largest probability. Leave the threshold at 0.5.",
                nameof(classifier));
        }

        _classifier = classifier;
    }

    object IWeightCheck.Step => _classifier;

    /// <summary>Whether the classifier for two labels accepts NaN for a missing feature.</summary>
    public override bool AcceptsMissingFeatures => _classifier.AcceptsMissingFeatures;

    /// <summary>Whether the classifier for two labels can use row weights.</summary>
    public override bool AcceptsWeights => _classifier is IWeightedBinaryClassifier<TModel> { AcceptsWeights: true };

    private protected override bool KeepsRowsWithoutWeight => true;

    /// <inheritdoc/>
    protected override OneVersusRestClassificationModel<TModel> FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<int> targets, FitOptions options, CancellationToken cancellationToken)
        => FitEach(features, targets, null, options, cancellationToken);

    /// <inheritdoc/>
    protected override OneVersusRestClassificationModel<TModel> FitWeightedCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<int> targets, ReadOnlySpan<double> weights, FitOptions options,
        CancellationToken cancellationToken)
        => FitEach(features, targets, weights.ToArray(), options, cancellationToken);

    private OneVersusRestClassificationModel<TModel> FitEach(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<int> targets, double[]? weights, FitOptions options, CancellationToken cancellationToken)
    {
        // The classifiers take a tensor. They share one copy.
        var data = new double[checked((int)features.FlattenedLength)];
        features.FlattenTo(data);
        var copy = Tensor.Create(data, features.Lengths);
        var rule = _classifier.LabelRule;
        var models = new TModel[Classes.Count];
        for (var position = 0; position < models.Length; position++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var labels = new double[targets.Length];
            for (var row = 0; row < labels.Length; row++)
            {
                labels[row] = targets[row] == position ? rule.PositiveLabel : rule.NegativeLabel;
            }

            var model = weights is null
                ? _classifier.Fit(copy, labels, options, cancellationToken)
                : ((IWeightedBinaryClassifier<TModel>)_classifier).FitWeighted(copy, labels, weights, options,
                    cancellationToken);

            // Other labels could turn the log odds around without any other sign.
            BinaryTargets.CheckRule(rule, model.LabelRule);
            models[position] = model;
        }

        return new OneVersusRestClassificationModel<TModel>(checked((int)features.Lengths[1]), Classes, models);
    }
}
