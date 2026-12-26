// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>A fitted ridge predictor for sparse features.</summary>
/// <remarks>It owns its state, so several threads can predict at once. It keeps no training rows.</remarks>
public sealed class SparseRidgeRegressionModel
{
    private readonly double[] _slopes;

    internal SparseRidgeRegressionModel(double intercept, double[] slopes, double penalty, int iterations,
        double errorBound)
    {
        Intercept = intercept;
        _slopes = slopes;
        Penalty = penalty;
        Iterations = iterations;
        ErrorBound = errorBound;
    }

    /// <summary>Number of input features.</summary>
    public int FeatureCount => _slopes.Length;

    /// <summary>Estimated response when all input features are zero.</summary>
    public double Intercept { get; }

    /// <summary>Slopes in input column order.</summary>
    public ReadOnlySpan<double> Slopes => _slopes;

    /// <summary>Multiplier used for the sum of squared slopes.</summary>
    public double Penalty { get; }

    /// <summary>Number of iterations that the fit took.</summary>
    public int Iterations { get; }

    /// <summary>Upper bound on the distance from the exact ridge fit, relative to the spread of the targets.</summary>
    /// <remarks>
    /// Take the differences between this model's predictions for the training rows and those of the exact fit. Their
    /// root mean square is at most this bound times the population standard deviation of the targets. The bound comes
    /// from the gradient of the loss. It does not include the rounding error in that gradient or in a prediction.
    /// </remarks>
    public double ErrorBound { get; }

    /// <summary>Returns predictions in input row order.</summary>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, or a
    /// value is not finite.</exception>
    /// <exception cref="OverflowException">A prediction is outside the finite double range.</exception>
    public double[] Predict(SparseMatrix<double> features)
    {
        ArgumentNullException.ThrowIfNull(features);
        CheckFeatures(features);
        var output = new double[features.RowCount];
        PredictChecked(features, output);
        return output;
    }

    /// <summary>Writes one prediction per row to a destination of exactly that length.</summary>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, the
    /// destination has the wrong length, or a value is not finite.</exception>
    /// <exception cref="OverflowException">A prediction is outside the finite double range.</exception>
    public void PredictInto(SparseMatrix<double> features, Span<double> destination)
    {
        ArgumentNullException.ThrowIfNull(features);
        CheckFeatures(features);
        if (features.RowCount != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per row.", nameof(destination));
        }

        PredictChecked(features, destination);
    }

    private void CheckFeatures(SparseMatrix<double> features)
    {
        if (features.ColumnCount != FeatureCount)
        {
            throw new ArgumentException($"Expected {FeatureCount} features per row.", nameof(features));
        }

        SparseData.CheckFeatures(features);
    }

    private void PredictChecked(SparseMatrix<double> features, Span<double> destination)
    {
        Matrix.MultiplyVector(features, _slopes, destination);
        TensorPrimitives.Add(destination, Intercept, destination);
        if (!destination.IsEmpty && !TensorPrimitives.IsFiniteAll<double>(destination))
        {
            throw new OverflowException("A prediction is outside the finite double range.");
        }
    }
}
