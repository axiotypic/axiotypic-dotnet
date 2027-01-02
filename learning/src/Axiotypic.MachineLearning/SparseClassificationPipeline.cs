// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>Fits column scales and a classifier together on the same sparse training rows.</summary>
/// <remarks>It uses the labels and the threshold of the classifier.</remarks>
public sealed class SparseClassificationPipeline<TModel> : ISparseBinaryClassifier<FittedSparseClassificationPipeline<TModel>>,
    IWeightCheck
    where TModel : ISparseBinaryClassificationModel
{
    private readonly SparseScaler _scaler;
    private readonly ISparseBinaryClassifier<TModel> _classifier;

    object IWeightCheck.Step => _scaler;

    internal SparseClassificationPipeline(SparseScaler scaler, ISparseBinaryClassifier<TModel> classifier)
    {
        _scaler = scaler;
        _classifier = classifier;
        LabelRule = classifier.LabelRule;
    }

    /// <inheritdoc/>
    public LabelRule LabelRule { get; }

    /// <summary>Learns the scales, then fits the classifier to the scaled rows. Inputs are borrowed.</summary>
    /// <param name="features">A nonempty sparse matrix with one row per observation and one column per feature.</param>
    /// <param name="targets">One original label per row. Both labels must occur.</param>
    /// <param name="options">Seed and worker limit for the fit, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the fit.</param>
    /// <returns>A fitted classifier that uses the original label rule.</returns>
    /// <exception cref="ArgumentException">There are no rows or no columns, the number of targets differs from the number
    /// of rows, a feature is not finite, a target is not one of the two labels, or all the targets have the same
    /// label.</exception>
    /// <exception cref="OverflowException">A column varies, but its scale is below the smallest normal double.</exception>
    /// <exception cref="InvalidOperationException">The classifier returned a model with a different label rule.</exception>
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
        var model = _classifier.Fit(scaled, targets, run, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        BinaryTargets.CheckRule(LabelRule, model.LabelRule);
        return new FittedSparseClassificationPipeline<TModel>(scaler, model);
    }
}
