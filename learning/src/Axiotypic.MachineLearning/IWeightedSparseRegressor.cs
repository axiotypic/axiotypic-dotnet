// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>A sparse regressor that can count some training rows more than others.</summary>
/// <typeparam name="TModel">The fitted model.</typeparam>
public interface IWeightedSparseRegressor<out TModel> : ISparseRegressor<TModel>
    where TModel : ISparseRegressionModel
{
    /// <summary>Whether every step of this plan accepts row weights. The default is true.</summary>
    bool AcceptsWeights => true;

    /// <summary>Fits a new model from borrowed sparse features, targets and weights in the same row order.</summary>
    /// <remarks>Each weight is finite and nonnegative. A row with weight zero must be valid but has no effect.
    /// At least one row must have positive weight.</remarks>
    /// <param name="features">A nonempty sparse matrix with one row per observation and one column per feature.</param>
    /// <param name="targets">One finite observed value per row, in input order.</param>
    /// <param name="weights">One finite, nonnegative weight per row, with at least one positive weight.</param>
    /// <param name="options">Seed and worker limit for the fit, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the fit.</param>
    /// <returns>A fitted predictor for rows with the same features.</returns>
    /// <exception cref="ArgumentException">The data or weights are invalid.</exception>
    /// <exception cref="NotSupportedException">A step cannot fit with weights.</exception>
    TModel FitWeighted(SparseMatrix<double> features, ReadOnlySpan<double> targets, ReadOnlySpan<double> weights,
        FitOptions? options = null, CancellationToken cancellationToken = default);
}
