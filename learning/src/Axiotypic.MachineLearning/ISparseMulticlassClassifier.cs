// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>A classifier for an outcome with several declared classes, from features that are mostly zero. It can be
/// fitted independently on each training partition.</summary>
/// <typeparam name="TModel">Type of the fitted classifier.</typeparam>
public interface ISparseMulticlassClassifier<out TModel> where TModel : ISparseMulticlassClassificationModel
{
    /// <summary>Whether the plan and its fitted model accept a stored NaN for a missing feature. The default is false.</summary>
    /// <remarks>Unstored entries are zeros. Infinities are always invalid, and every target must be a declared class.</remarks>
    bool AcceptsMissingFeatures => false;

    /// <summary>The classes that the targets can have, in the order of the probability columns.</summary>
    ClassLabels Classes { get; }

    /// <summary>Fits a fresh model from rows of features and one label per row. Inputs are borrowed.</summary>
    /// <param name="features">A nonempty sparse matrix with one row per observation and one column per feature.</param>
    /// <param name="targets">One declared label per row. Every declared class must occur.</param>
    /// <param name="options">Seed and worker limit for the fit, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the fit.</param>
    /// <returns>A fitted classifier with the same classes in the same order.</returns>
    /// <exception cref="ArgumentException">The data have the wrong shape, a feature is not valid, a target is not one of
    /// the declared classes, or a declared class has no row.</exception>
    TModel Fit(SparseMatrix<double> features, string[] targets, FitOptions? options = null,
        CancellationToken cancellationToken = default);
}
