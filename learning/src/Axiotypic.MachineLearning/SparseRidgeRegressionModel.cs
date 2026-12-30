// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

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

    // Takes over the array of slopes, so the caller must not change it later.
    internal SparseRidgeRegressionModel(double scaledIntercept, int interceptExponent, double[] scaledSlopes,
        int slopeExponent, double penalty, int iterations, double errorBound)
    {
        Intercept = Math.ScaleB(scaledIntercept, interceptExponent);
        var rounded = Math.ScaleB(Intercept, -interceptExponent) != scaledIntercept;
        _slopes = scaledSlopes;
        if (slopeExponent != 0)
        {
            _slopes = new double[scaledSlopes.Length];
            for (var j = 0; j < _slopes.Length; j++)
            {
                _slopes[j] = Math.ScaleB(scaledSlopes[j], slopeExponent);
                rounded |= Math.ScaleB(_slopes[j], -slopeExponent) != scaledSlopes[j];
            }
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

    /// <summary>Slopes in input column order, on the scaled features if a scaler was fitted.</summary>
    /// <remarks>Holding other features fixed, increasing a feature by one adds its slope to the prediction. A very
    /// small slope can round to zero here. Predictions use the additional precision retained by the model.</remarks>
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

    /// <summary>Gets what a saved file of this model keeps from the training rows.</summary>
    /// <remarks>It is always <see cref="SavedTrainingData.None"/>. That does not make a file anonymous, because the
    /// coefficients come from the rows. A slope can describe one row if only that row has a value in the column.</remarks>
    public SavedTrainingData TrainingData => SparsePipelineFormat.TrainingDataOf(this);

    // The constructor makes the same model from these values.
    internal (double Intercept, int InterceptExponent, double[] Slopes, int SlopeExponent) State => _scaledSlopes is null
        ? (Intercept, 0, _slopes, 0)
        : (_scaledIntercept, _interceptExponent, _scaledSlopes, _slopeExponent);

    /// <summary>Reads one saved model to the end of a stream, and leaves the stream open.</summary>
    /// <remarks>The new model predicts from exactly the same numbers as the original. The last digits of a prediction
    /// can still depend on the processor and the version of .NET, as they do without a file. The new model cannot
    /// continue training. Use <see cref="SparsePipeline.Load{TModel}"/> for a model that was saved with its column
    /// scales.</remarks>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown version or step, exceeds a limit, or
    /// holds a pipeline.</exception>
    public static SparseRidgeRegressionModel Load(Stream source, SavedFileLimits? limits = null) =>
        SparsePipelineFormat.LoadModel(source, limits ?? SavedFileLimits.Default);

    /// <summary>Writes this model to a stream as one complete file for prediction, and leaves the stream open.</summary>
    /// <param name="destination">Receives nothing if the file exceeds a limit.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="NotSupportedException">The file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        SparsePipelineFormat.Save(destination, null, this, limits ?? SavedFileLimits.Default);

    /// <summary>Returns predictions in input row order.</summary>
    /// <param name="features">One row per observation, with the training columns in their original order. Unstored
    /// entries are zero.</param>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, or a
    /// value is not finite.</exception>
    /// <exception cref="OverflowException">A prediction is outside the finite double range.</exception>
    public double[] Predict(SparseMatrix<double> features)
    {
        ArgumentNullException.ThrowIfNull(features);
        SparseData.CheckFeatures(features, FeatureCount);
        var output = new double[features.RowCount];
        PredictChecked(features, output);
        return output;
    }

    /// <summary>Writes one prediction per row to a destination of exactly that length.</summary>
    /// <param name="features">One row per observation, with the training columns in their original order. Unstored
    /// entries are zero.</param>
    /// <param name="destination">A separate buffer with exactly one element per row, in input order.</param>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, the
    /// destination has the wrong length, or a value is not finite.</exception>
    /// <exception cref="OverflowException">A prediction is outside the finite double range.</exception>
    public void PredictInto(SparseMatrix<double> features, Span<double> destination)
    {
        ArgumentNullException.ThrowIfNull(features);
        SparseData.CheckFeatures(features, FeatureCount);
        if (features.RowCount != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per row.", nameof(destination));
        }

        PredictChecked(features, destination);
    }

    private void PredictChecked(SparseMatrix<double> features, Span<double> destination)
    {
        if (_scaledSlopes is null)
        {
            Matrix.MultiplyVector(features, _slopes, destination);
            PinnedPrimitives.Add(destination, Intercept, destination);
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
