// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>A fitted ridge predictor for sparse features.</summary>
/// <remarks>It owns its state, so several threads can predict at once. It keeps no training rows.</remarks>
public sealed class SparseRidgeRegressionModel : ISparseRegressionModel
{
    private readonly double[] _slopes;

    // The coefficients are these values times powers of two. The slopes are null if every coefficient is a double.
    private readonly double[]? _scaledSlopes;
    private readonly int _slopeExponent;
    private readonly double _scaledIntercept;
    private readonly int _interceptExponent;

    internal SparseRidgeRegressionModel(double scaledIntercept, int interceptExponent, double[] scaledSlopes,
        int slopeExponent, double penalty, int iterations, double errorBound)
    {
        Intercept = Math.ScaleB(scaledIntercept, interceptExponent);
        var rounded = Math.ScaleB(Intercept, -interceptExponent) != scaledIntercept;
        _slopes = new double[scaledSlopes.Length];
        for (var j = 0; j < _slopes.Length; j++)
        {
            _slopes[j] = Math.ScaleB(scaledSlopes[j], slopeExponent);
            rounded |= Math.ScaleB(_slopes[j], -slopeExponent) != scaledSlopes[j];
        }

        if (!double.IsFinite(Intercept) || !TensorPrimitives.IsFiniteAll<double>(_slopes))
        {
            throw new OverflowException("A ridge coefficient is outside the finite double range.");
        }

        if (rounded)
        {
            _scaledSlopes = scaledSlopes;
            (_slopeExponent, _scaledIntercept, _interceptExponent) = (slopeExponent, scaledIntercept, interceptExponent);
        }

        Penalty = penalty;
        Iterations = iterations;
        ErrorBound = errorBound;
    }

    /// <summary>Number of input features.</summary>
    public int FeatureCount => _slopes.Length;

    /// <summary>Estimated response when all input features are zero.</summary>
    public double Intercept { get; }

    /// <summary>Slopes in input column order.</summary>
    /// <remarks>
    /// A slope can be too small for a double to hold all its digits, and then this value is rounded, perhaps to zero.
    /// Predictions use every digit.
    /// </remarks>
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
        if (_scaledSlopes is null)
        {
            Matrix.MultiplyVector(features, _slopes, destination);
            TensorPrimitives.Add(destination, Intercept, destination);
            if (destination.IsEmpty || TensorPrimitives.IsFiniteAll<double>(destination))
            {
                return;
            }
        }

        // A product or a partial sum can overflow in a row whose prediction does not.
        for (var row = 0; row < destination.Length; row++)
        {
            if (_scaledSlopes is not null || !double.IsFinite(destination[row]))
            {
                destination[row] = PredictExactly(features.RowColumns(row), features.RowValues(row));
                if (!double.IsFinite(destination[row]))
                {
                    throw new OverflowException("A prediction is outside the finite double range.");
                }
            }
        }
    }

    // Rounds once, at the end. This is far slower than an ordinary sum.
    private double PredictExactly(ReadOnlySpan<int> columns, ReadOnlySpan<double> values)
    {
        var slopes = _scaledSlopes ?? _slopes;
        var sum = new ExactProductSum();
        sum.AddProduct(_scaledSlopes is null ? Intercept : _scaledIntercept, 1, _interceptExponent);
        for (var k = 0; k < columns.Length; k++)
        {
            sum.AddProduct(values[k], slopes[columns[k]], _slopeExponent);
        }

        return sum.GetSum();
    }
}
