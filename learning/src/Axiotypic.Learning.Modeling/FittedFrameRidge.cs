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

    /// <summary>Predicts in input order. Only the named predictors are required.</summary>
    /// <exception cref="ArgumentException">The frame is empty, a predictor is incompatible or the matrix is too large.</exception>
    /// <exception cref="OverflowException">A scaled value or prediction is outside the finite double range.</exception>
    public double[] Predict(IReadOnlyDataFrame data) => Predict(Encoder.Transform(data));

    /// <summary>Writes one prediction per row. Supply a destination of exactly that length.</summary>
    /// <exception cref="ArgumentException">The data cannot be encoded or the destination length is wrong.</exception>
    /// <exception cref="OverflowException">A scaled value or prediction is outside the finite double range.</exception>
    public void PredictInto(IReadOnlyDataFrame data, Span<double> destination) =>
        Model.PredictInto(Encoder.Transform(data).AsTensorSpan(), destination);

    internal double[] Predict(DesignMatrix matrix)
    {
        var predictions = new double[matrix.RowCount];
        Model.PredictInto(matrix.AsTensorSpan(), predictions);
        return predictions;
    }
}
