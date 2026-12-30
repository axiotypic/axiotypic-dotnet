// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>A fitted predictor of one real-valued response per row, from features that are mostly zero.</summary>
public interface ISparseRegressionModel
{
    /// <summary>Number of input features, excluding any intercept supplied by the model.</summary>
    int FeatureCount { get; }

    /// <summary>Returns predictions in input row order.</summary>
    /// <param name="features">One row per observation, with the training columns in their original order. Unstored
    /// entries are zero.</param>
    double[] Predict(SparseMatrix<double> features);

    /// <summary>Writes one prediction per row to a destination of exactly that length.</summary>
    /// <param name="features">One row per observation, with the training columns in their original order. Unstored
    /// entries are zero.</param>
    /// <param name="destination">A separate buffer with exactly one element per row, in input order.</param>
    void PredictInto(SparseMatrix<double> features, Span<double> destination);
}
