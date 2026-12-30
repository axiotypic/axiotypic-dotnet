// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>Base for fitted multiclass classifiers that check the features and the probabilities.</summary>
/// <remarks>A derived class only has to give the probabilities. This class picks the labels.</remarks>
public abstract class MulticlassClassificationModel : IMulticlassClassificationModel
{
    // Half a megabyte of probabilities at a time is enough to pick labels.
    private const int MaxBatchValues = 1 << 16;

    /// <summary>Records the positive width of the training inputs and the classes.</summary>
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
    /// <exception cref="InvalidOperationException">The derived class gave a row that does not hold probabilities.</exception>
    public Tensor<double> PredictProbabilities(Tensor<double> features)
    {
        ArgumentNullException.ThrowIfNull(features);
        var view = features.AsReadOnlyTensorSpan();
        var rows = DenseData.CheckWidth(view, FeatureCount);
        DenseData.CheckFeatures(view, acceptsMissingFeatures: AcceptsMissingFeatures);
        var output = new double[checked(rows * Classes.Count)];
        PredictChecked(view, output, []);
        return Tensor.Create(output, [rows, Classes.Count]);
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features or the destination have the wrong shape, they overlap, or a value
    /// is not valid.</exception>
    /// <exception cref="InvalidOperationException">The derived class gave a row that does not hold probabilities.</exception>
    public void PredictProbabilitiesInto(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        if ((long)DenseData.CheckWidth(features, FeatureCount) * Classes.Count != destination.Length)
        {
            throw new ArgumentException($"Supply {Classes.Count} destination elements per row, one for each class.",
                nameof(destination));
        }

        DenseData.CheckFeatures(features, destination, AcceptsMissingFeatures);
        PredictChecked(features, destination, []);
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have the wrong shape, or a value is not valid.</exception>
    /// <exception cref="InvalidOperationException">The derived class gave a row that does not hold probabilities.</exception>
    public string[] PredictLabels(Tensor<double> features)
    {
        ArgumentNullException.ThrowIfNull(features);
        var view = features.AsReadOnlyTensorSpan();
        var labels = new string[DenseData.CheckWidth(view, FeatureCount)];
        DenseData.CheckFeatures(view, acceptsMissingFeatures: AcceptsMissingFeatures);

        // The probabilities of all rows can need far more memory than the features and the labels, or not fit in an array.
        var batch = Math.Min(labels.Length, Math.Max(1, MaxBatchValues / Classes.Count));
        var buffer = new double[batch * Classes.Count];
        for (var start = 0; start < labels.Length; start += batch)
        {
            var rows = Math.Min(batch, labels.Length - start);
            PredictChecked(view.Slice(start..(start + rows), ..), buffer.AsSpan(0, rows * Classes.Count),
                labels.AsSpan(start, rows), start);
        }

        return labels;
    }

    /// <summary>Writes the probabilities for a nonempty matrix of validated features.</summary>
    /// <remarks>Each row must hold values from 0 to 1 whose sum is within 0.00001 of 1. Write every value, because the
    /// destination can hold earlier ones. It does not overlap the features. <see cref="PredictLabels"/> calls this for a
    /// batch of rows at a time, so the probabilities of a row must not depend on the other rows.</remarks>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="destination">A buffer of rows × classes values, one complete row after another.</param>
    protected abstract void PredictProbabilitiesCore(in ReadOnlyTensorSpan<double> features, Span<double> destination);

    // Also picks a label for each row, unless the span of labels is empty. The first row is only for the message.
    private void PredictChecked(in ReadOnlyTensorSpan<double> features, Span<double> destination, Span<string> labels,
        int firstRow = 0)
    {
        if (destination.IsEmpty)
        {
            return;
        }

        PredictProbabilitiesCore(features, destination);
        for (var (row, start) = (0, 0); start < destination.Length; row++, start += Classes.Count)
        {
            if (!ProbabilityRows.TryPick(destination.Slice(start, Classes.Count), out var column))
            {
                throw new InvalidOperationException($"The model gave row {firstRow + row} values that are not probabilities from "
                    + "0 to 1 with a sum of 1.");
            }

            if (!labels.IsEmpty)
            {
                labels[row] = Classes[column];
            }
        }
    }
}
