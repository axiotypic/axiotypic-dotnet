// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>A classifier for an outcome with two labels, from features that are mostly zero. It can be fitted
/// independently on each training partition.</summary>
/// <typeparam name="TModel">Type of the fitted classifier.</typeparam>
public interface ISparseBinaryClassifier<out TModel> where TModel : ISparseBinaryClassificationModel
{
    /// <summary>Whether the plan and its fitted model accept a stored NaN for a missing feature. The default is false.</summary>
    /// <remarks>Unstored entries are zeros. Infinities are always invalid, and every target must be one of the two
    /// labels.</remarks>
    bool AcceptsMissingFeatures => false;

    /// <summary>The two labels that the targets can have, and the rule that the fitted model uses to pick one.</summary>
    LabelRule LabelRule { get; }

    /// <summary>Fits a fresh model from rows of features and one label per row. Inputs are borrowed.</summary>
    /// <param name="features">A nonempty sparse matrix with one row per observation and one column per feature.</param>
    /// <param name="targets">One original label per row. Both labels must occur.</param>
    /// <param name="options">Seed and worker limit for the fit, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the fit.</param>
    /// <returns>A fitted classifier that uses the original label rule.</returns>
    /// <exception cref="ArgumentException">The data have the wrong shape, a feature is not valid, a target is not one of
    /// the two labels, or all the targets have the same label.</exception>
    TModel Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets, FitOptions? options = null,
        CancellationToken cancellationToken = default);
}
