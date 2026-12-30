// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>Base for fitted classifiers with several declared classes. It checks the shape and values of a feature
/// matrix.</summary>
/// <remarks>A derived class only has to give the probabilities. This class turns them into labels.</remarks>
public abstract class MulticlassClassificationModel : IMulticlassClassificationModel
{
    /// <summary>Records the positive width of the training inputs and the declared classes.</summary>
    /// <param name="featureCount">Number of training columns, excluding the intercept.</param>
    /// <param name="classes">The classes in the order of the probability columns.</param>
    protected MulticlassClassificationModel(int featureCount, ClassLabels classes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(featureCount);
        ArgumentNullException.ThrowIfNull(classes);
        FeatureCount = featureCount;
        Classes = classes;
    }

    /// <inheritdoc/>
    public int FeatureCount { get; }

    /// <inheritdoc/>
    public ClassLabels Classes { get; }

    /// <inheritdoc/>
    public virtual bool AcceptsMissingFeatures => false;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have the wrong shape, or a value is not valid.</exception>
    /// <exception cref="OverflowException">A calculation left the range of a double, so a result is not a
    /// number.</exception>
    public Tensor<double> PredictProbabilities(Tensor<double> features)
    {
        var (values, rows) = Predict(features);
        return Tensor.Create(values, [rows, Classes.Count]);
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features or the destination have the wrong shape, they overlap, or a
    /// value is not valid.</exception>
    /// <exception cref="OverflowException">A calculation left the range of a double, so a result is not a
    /// number.</exception>
    public void PredictProbabilitiesInto(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        if ((long)DenseData.CheckWidth(features, FeatureCount) * Classes.Count != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per row and class.", nameof(destination));
        }

        DenseData.CheckFeatures(features, destination, AcceptsMissingFeatures);
        PredictChecked(features, destination);
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have the wrong shape, or a value is not valid.</exception>
    /// <exception cref="OverflowException">A calculation left the range of a double, so a result is not a
    /// number.</exception>
    public string[] PredictLabels(Tensor<double> features)
    {
        var (values, rows) = Predict(features);
        var labels = new string[rows];
        for (var row = 0; row < rows; row++)
        {
            labels[row] = Classes.Labels[ClassLabels.Decide(values.AsSpan(row * Classes.Count, Classes.Count))];
        }

        return labels;
    }

    /// <summary>Writes the probabilities for a nonempty matrix of validated features.</summary>
    /// <remarks>The destination does not overlap the features. The probabilities of a row must each be from 0 to 1, and
    /// add up to 1 apart from rounding.</remarks>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="destination">A separate buffer with one element per row and class. Write one whole row after
    /// another, with the classes in the order of <see cref="Classes"/>.</param>
    protected abstract void PredictProbabilitiesCore(in ReadOnlyTensorSpan<double> features, Span<double> destination);

    private (double[] Values, int Rows) Predict(Tensor<double> features)
    {
        ArgumentNullException.ThrowIfNull(features);
        var view = features.AsReadOnlyTensorSpan();
        var rows = DenseData.CheckWidth(view, FeatureCount);
        DenseData.CheckFeatures(view, acceptsMissingFeatures: AcceptsMissingFeatures);
        var values = new double[checked(rows * Classes.Count)];
        PredictChecked(view, values);
        return (values, rows);
    }

    private void PredictChecked(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        if (destination.IsEmpty)
        {
            return;
        }

        PredictProbabilitiesCore(features, destination);
        if (TensorPrimitives.IsNaNAny<double>(destination))
        {
            throw new OverflowException(
                "A prediction is not a number, because a calculation left the range of a double.");
        }
    }
}
