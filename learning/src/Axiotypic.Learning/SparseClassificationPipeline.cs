// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>Fits column scales and a classifier together on the same sparse training rows.</summary>
/// <remarks>It uses the labels and the threshold of the classifier.</remarks>
public sealed class SparseClassificationPipeline<TModel> : ISparseBinaryClassifier<FittedSparseClassificationPipeline<TModel>>
    where TModel : ISparseBinaryClassificationModel
{
    private readonly SparseScaler _scaler;
    private readonly ISparseBinaryClassifier<TModel> _classifier;

    internal SparseClassificationPipeline(SparseScaler scaler, ISparseBinaryClassifier<TModel> classifier)
    {
        _scaler = scaler;
        _classifier = classifier;
        LabelRule = classifier.LabelRule;
    }

    /// <inheritdoc/>
    public LabelRule LabelRule { get; }

    /// <summary>Learns the scales, then fits the classifier to the scaled rows. Inputs are borrowed.</summary>
    /// <exception cref="ArgumentException">There are no rows or no columns, the number of targets differs from the number
    /// of rows, a feature is not finite, a target is not one of the two labels, or all the targets have the same
    /// label.</exception>
    /// <exception cref="OverflowException">A column varies, but its scale is below the smallest normal double.</exception>
    public FittedSparseClassificationPipeline<TModel> Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets,
        FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        cancellationToken.ThrowIfCancellationRequested();
        var run = FitOptions.Resolve(options);
        DenseData.TrainingShape([features.RowCount, features.ColumnCount], targets.Length);
        SparseData.CheckFeatures(features);

        // The classifier gets the labels as they are. This only refuses the ones that no classifier could use.
        _ = BinaryTargets.EncodeTraining(LabelRule, targets);
        var scaler = _scaler.FitValidated(features);
        var scaled = scaler.TransformValidated(features);
        cancellationToken.ThrowIfCancellationRequested();
        return new FittedSparseClassificationPipeline<TModel>(scaler, _classifier.Fit(scaled, targets, run, cancellationToken));
    }
}

/// <summary>Fitted column scales and the classification model trained on the scaled features.</summary>
public sealed class FittedSparseClassificationPipeline<TModel> : ISparseBinaryClassificationModel
    where TModel : ISparseBinaryClassificationModel
{
    internal FittedSparseClassificationPipeline(FittedSparseScaler scaler, TModel model)
    {
        Scaler = scaler;
        Model = model;
    }

    /// <summary>Scales learned on the training rows.</summary>
    public FittedSparseScaler Scaler { get; }

    /// <summary>The fitted model. Its coefficients refer to scaled features.</summary>
    public TModel Model { get; }

    /// <inheritdoc/>
    public int FeatureCount => Scaler.FeatureCount;

    /// <inheritdoc/>
    public LabelRule LabelRule => Model.LabelRule;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, or a value
    /// is not finite.</exception>
    /// <exception cref="OverflowException">A scaled value is outside the finite double range.</exception>
    public double[] PredictLogOdds(SparseMatrix<double> features) => Model.PredictLogOdds(Scaler.Transform(features));

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, the
    /// destination has the wrong length, or a value is not finite.</exception>
    /// <exception cref="OverflowException">A scaled value is outside the finite double range.</exception>
    public void PredictLogOddsInto(SparseMatrix<double> features, Span<double> destination) =>
        Model.PredictLogOddsInto(Transform(features, destination), destination);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, or a value
    /// is not finite.</exception>
    /// <exception cref="OverflowException">A scaled value is outside the finite double range.</exception>
    public double[] PredictProbabilities(SparseMatrix<double> features) =>
        Model.PredictProbabilities(Scaler.Transform(features));

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, the
    /// destination has the wrong length, or a value is not finite.</exception>
    /// <exception cref="OverflowException">A scaled value is outside the finite double range.</exception>
    public void PredictProbabilitiesInto(SparseMatrix<double> features, Span<double> destination) =>
        Model.PredictProbabilitiesInto(Transform(features, destination), destination);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, or a value
    /// is not finite.</exception>
    /// <exception cref="OverflowException">A scaled value is outside the finite double range.</exception>
    public double[] PredictLabels(SparseMatrix<double> features) => Model.PredictLabels(Scaler.Transform(features));

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, the
    /// destination has the wrong length, or a value is not finite.</exception>
    /// <exception cref="OverflowException">A scaled value is outside the finite double range.</exception>
    public void PredictLabelsInto(SparseMatrix<double> features, Span<double> destination) =>
        Model.PredictLabelsInto(Transform(features, destination), destination);

    private SparseMatrix<double> Transform(SparseMatrix<double> features, ReadOnlySpan<double> destination)
    {
        ArgumentNullException.ThrowIfNull(features);
        return features.RowCount == destination.Length
            ? Scaler.Transform(features)
            : throw new ArgumentException("Supply one destination element per row.", nameof(destination));
    }
}
