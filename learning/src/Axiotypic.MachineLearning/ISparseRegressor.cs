// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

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
