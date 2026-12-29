// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>A classifier that can count some training rows for more or less than others.</summary>
/// <typeparam name="TModel">Type of the fitted classifier.</typeparam>
public interface IWeightedBinaryClassifier<out TModel> : IBinaryClassifier<TModel> where TModel : IBinaryClassificationModel
{
    /// <summary>Whether every step of this plan can use row weights. The default is true.</summary>
    bool AcceptsWeights => true;

    /// <summary>Fits a fresh model from borrowed features, labels and row weights.</summary>
    /// <remarks>A row with weight 2 counts twice. A row with weight 0 must be valid but has no effect on the fit.</remarks>
    /// <param name="features">One row per observation.</param>
    /// <param name="targets">One of the two labels per row.</param>
    /// <param name="weights">One finite weight of 0 or more per row. Each label needs positive total weight.</param>
    /// <param name="options">Settings for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the fit.</param>
    /// <exception cref="ArgumentException">The shape, a feature, a label or a weight is invalid, or a label has no
    /// weight.</exception>
    /// <exception cref="NotSupportedException"><see cref="AcceptsWeights"/> is false.</exception>
    TModel FitWeighted(Tensor<double> features, double[] targets, double[] weights, FitOptions? options = null,
        CancellationToken cancellationToken = default);
}
