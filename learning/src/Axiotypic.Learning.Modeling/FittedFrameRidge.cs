// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Learning.Modeling;

/// <summary>A fitted encoder and the ridge coefficients for its columns. Neither keeps the training rows.</summary>
public sealed class FittedFrameRidge
{
    internal FittedFrameRidge(FittedFeaturePlan encoder, RidgeRegressionModel model) =>
        (Encoder, Model) = (encoder, model);

    /// <summary>Gets the learned preparation rules and the schema in coefficient order.</summary>
    public FittedFeaturePlan Encoder { get; }

    /// <summary>Gets the regression on the encoded columns, including the intercept.</summary>
    public RidgeRegressionModel Model { get; }

    /// <summary>Predicts in input order. A frame with the required predictors and no rows gives an empty array.</summary>
    /// <exception cref="ArgumentException">A predictor is incompatible or the matrix is too large.</exception>
    /// <exception cref="OverflowException">A scaled value or prediction is outside the finite double range.</exception>
    public double[] Predict(IReadOnlyDataFrame data) => Predict(data, null);

    /// <summary>Writes one prediction per row after all predictions succeed.</summary>
    /// <exception cref="ArgumentException">The data cannot be encoded, the destination length is wrong
    /// or the destination overlaps an input predictor.</exception>
    /// <exception cref="OverflowException">A scaled value or prediction is outside the finite double range.</exception>
    public void PredictInto(IReadOnlyDataFrame data, Span<double> destination)
    {
        ArgumentNullException.ThrowIfNull(data);
        var frame = new FrameColumnIndex(data);
        if (frame.RowCount != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per row.", nameof(destination));
        }

        Predict(frame, null, destination).CopyTo(destination);
    }

    internal double[] Predict(IReadOnlyDataFrame data, int[]? sourceRows)
    {
        ArgumentNullException.ThrowIfNull(data);
        return Predict(new FrameColumnIndex(data), sourceRows, default);
    }

    private double[] Predict(FrameColumnIndex frame, int[]? sourceRows, ReadOnlySpan<double> destination)
    {
        var (matrix, predictions) = Encoder.Encode(frame, sourceRows, destination);
        return Predict(matrix, predictions, sourceRows);
    }

    internal double[] Predict(DesignMatrix matrix, double[] predictions, int[]? sourceRows)
    {
        try
        {
            Model.PredictInto(matrix.AsTensorSpan(), predictions);
        }
        catch (OverflowException error)
        {
            // The model checks the output as a whole. Locate an offending row only on failure.
            var row = Array.FindIndex(predictions, static value => !double.IsFinite(value));
            if (row < 0)
            {
                throw;
            }

            throw new OverflowException($"Prediction at row {sourceRows?[row] ?? row} is outside the finite double range.", error);
        }

        return predictions;
    }
}
