// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>A sparse binary classifier that can count some training rows more than others.</summary>
/// <typeparam name="TModel">The fitted model.</typeparam>
public interface IWeightedSparseBinaryClassifier<out TModel> : ISparseBinaryClassifier<TModel>
    where TModel : ISparseBinaryClassificationModel
{
    /// <summary>Whether every step of this plan accepts row weights. The default is true.</summary>
    bool AcceptsWeights => true;

    /// <summary>Fits a new model from borrowed sparse features, labels and weights in the same row order.</summary>
    /// <remarks>Each weight is finite and nonnegative. A row with weight zero must be valid but has no effect.
    /// Both labels must have positive weight.</remarks>
    /// <param name="features">A nonempty sparse matrix with one row per observation and one column per feature.</param>
    /// <param name="targets">One original label per row. Both labels must occur among rows with positive
    /// weight.</param>
    /// <param name="weights">One finite, nonnegative weight per row, with at least one positive weight.</param>
    /// <param name="options">Seed and worker limit for the fit, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the fit.</param>
    /// <returns>A fitted classifier that uses the original label rule.</returns>
    /// <exception cref="ArgumentException">The data or weights are invalid.</exception>
    /// <exception cref="NotSupportedException">A step cannot fit with weights.</exception>
    TModel FitWeighted(SparseMatrix<double> features, ReadOnlySpan<double> targets, ReadOnlySpan<double> weights,
        FitOptions? options = null, CancellationToken cancellationToken = default);
}
