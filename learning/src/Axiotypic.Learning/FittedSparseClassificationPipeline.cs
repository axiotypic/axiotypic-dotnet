// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Learning;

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
