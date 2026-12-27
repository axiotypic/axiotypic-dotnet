// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Learning;

/// <summary>A fitted predictor for one real-valued response per row.</summary>
public interface IRegressionModel
{
    /// <summary>Whether this model accepts NaN for a missing feature. The default is false. Infinities are invalid.</summary>
    bool AcceptsMissingFeatures => false;

    /// <summary>Number of input features, excluding any intercept supplied by the model.</summary>
    int FeatureCount { get; }

    /// <summary>Returns predictions in input row order.</summary>
    double[] Predict(Tensor<double> features);

    /// <summary>Writes one prediction per row to a disjoint destination of exactly that length.</summary>
    void PredictInto(in ReadOnlyTensorSpan<double> features, Span<double> destination);
}

/// <summary>Base for fitted regression models that check the shape and values of a feature matrix.</summary>
public abstract class RegressionModel : IRegressionModel
{
    /// <summary>Records the positive width of the training inputs.</summary>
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
    protected abstract void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination);
}
