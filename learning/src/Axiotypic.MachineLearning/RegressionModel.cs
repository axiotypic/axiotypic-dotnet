// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>Base for fitted regression models that check the shape and values of a feature matrix.</summary>
public abstract class RegressionModel : IRegressionModel
{
    /// <summary>Records the positive width of the training inputs.</summary>
    /// <param name="featureCount">Number of training columns, excluding the intercept.</param>
    protected RegressionModel(int featureCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(featureCount);
        FeatureCount = featureCount;
    }

    /// <inheritdoc/>
    public int FeatureCount { get; }

    /// <inheritdoc/>
    public virtual bool AcceptsMissingFeatures => false;

    /// <inheritdoc/>
    public double[] Predict(Tensor<double> features)
    {
        ArgumentNullException.ThrowIfNull(features);
        var view = features.AsReadOnlyTensorSpan();
        var output = new double[ValidateFeatures(view)];
        PredictChecked(view, output);
        return output;
    }

    /// <inheritdoc/>
    public void PredictInto(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        if (DenseData.CheckWidth(features, FeatureCount) != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per row.", nameof(destination));
        }

        DenseData.CheckFeatures(features, destination, AcceptsMissingFeatures);
        PredictChecked(features, destination);
    }

    /// <summary>Checks the prediction shape and input values and returns the observation count.</summary>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    protected int ValidateFeatures(in ReadOnlyTensorSpan<double> features)
    {
        var rows = DenseData.CheckWidth(features, FeatureCount);
        DenseData.CheckFeatures(features, acceptsMissingFeatures: AcceptsMissingFeatures);
        return rows;
    }

    private void PredictChecked(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        if (!destination.IsEmpty)
        {
            PredictCore(features, destination);
            if (!TensorPrimitives.IsFiniteAll((ReadOnlySpan<double>)destination))
            {
                throw new OverflowException("A prediction is outside the finite double range.");
            }
        }
    }

    /// <summary>Predicts from a nonempty matrix of validated features into a disjoint buffer.</summary>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="destination">A separate buffer with exactly one element per row, in input order.</param>
    protected abstract void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination);
}
