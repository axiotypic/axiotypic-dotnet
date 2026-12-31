// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>Base for fitted classifiers with several declared classes. It checks the shape and values of a feature
/// matrix.</summary>
/// <remarks>A derived class only has to give the probabilities. This class turns them into labels.</remarks>
public abstract class MulticlassClassificationModel : IMulticlassClassificationModel
{
    // Half a megabyte of probabilities at a time is enough to pick labels.
    private const int MaxBatchValues = 1 << 16;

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
        ArgumentNullException.ThrowIfNull(features);
        var view = features.AsReadOnlyTensorSpan();
        var rows = DenseData.CheckWidth(view, FeatureCount);
        DenseData.CheckFeatures(view, acceptsMissingFeatures: AcceptsMissingFeatures);
        var values = new double[checked(rows * Classes.Count)];
        PredictChecked(view, values);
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
        ArgumentNullException.ThrowIfNull(features);
        return PredictLabelsSpan(features.AsReadOnlyTensorSpan());
    }

    internal string[] PredictLabelsSpan(in ReadOnlyTensorSpan<double> features)
    {
        var count = DenseData.CheckWidth(features, FeatureCount);
        DenseData.CheckFeatures(features, acceptsMissingFeatures: AcceptsMissingFeatures);
        var labels = new string[count];

        // The probabilities of all rows can need far more memory than the features and the labels, or not fit in an array.
        var batch = Math.Min(count, Math.Max(1, MaxBatchValues / Classes.Count));
        var buffer = new double[batch * Classes.Count];
        var start = 0;
        while (start < count)
        {
            var rows = Math.Min(batch, count - start);
            PredictChecked(features.Slice(start..(start + rows), ..), buffer.AsSpan(0, rows * Classes.Count));
            for (var row = 0; row < rows; row++)
            {
                var probabilities = buffer.AsSpan(row * Classes.Count, Classes.Count);
                labels[start + row] = Classes.Labels[ClassLabels.Decide(probabilities)];
            }

            // Adding a whole batch after the last rows could overflow.
            start += rows;
        }

        return labels;
    }

    /// <summary>Writes the probabilities for a nonempty matrix of validated features.</summary>
    /// <remarks>The destination does not overlap the features. The probabilities of a row must each be from 0 to 1, and
    /// add up to 1 apart from rounding. Write every value, because the destination can hold earlier ones.
    /// <see cref="PredictLabels"/> calls this for a batch of rows at a time, so the probabilities of a row must not
    /// depend on the other rows.</remarks>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="destination">A separate buffer with one element per row and class. Write one whole row after
    /// another, with the classes in the order of <see cref="Classes"/>.</param>
    protected abstract void PredictProbabilitiesCore(in ReadOnlyTensorSpan<double> features, Span<double> destination);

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
