// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>An estimator for features that are mostly zero. It can be fitted independently on each training partition.
/// </summary>
/// <typeparam name="TModel">Type of the fitted predictor.</typeparam>
public interface ISparseRegressor<out TModel> where TModel : ISparseRegressionModel
{
    /// <summary>Whether the plan and its fitted model accept a stored NaN for a missing feature. The default is false.</summary>
    /// <remarks>Unstored entries are zeros. Infinities and nonfinite targets are always invalid.</remarks>
    bool AcceptsMissingFeatures => false;

    /// <summary>Fits a fresh model from rows of features and one target per row. Inputs are borrowed.</summary>
    TModel Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets, FitOptions? options = null,
        CancellationToken cancellationToken = default);
}

/// <summary>A fitted predictor of one real-valued response per row, from features that are mostly zero.</summary>
public interface ISparseRegressionModel
{
    /// <summary>Number of input features, excluding any intercept supplied by the model.</summary>
    int FeatureCount { get; }

    /// <summary>Returns predictions in input row order.</summary>
    double[] Predict(SparseMatrix<double> features);

    /// <summary>Writes one prediction per row to a destination of exactly that length.</summary>
    void PredictInto(SparseMatrix<double> features, Span<double> destination);
}
