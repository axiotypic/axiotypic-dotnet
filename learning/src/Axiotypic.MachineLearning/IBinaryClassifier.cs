// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>A classifier for an outcome with two labels. It can be fitted independently on each training partition.</summary>
/// <typeparam name="TModel">Type of the fitted classifier.</typeparam>
public interface IBinaryClassifier<out TModel> where TModel : IBinaryClassificationModel
{
    /// <summary>Whether the plan and its fitted model accept NaN for a missing feature. The default is false.</summary>
    /// <remarks>Infinities are always invalid, and every target must be one of the two labels.</remarks>
    bool AcceptsMissingFeatures => false;

    /// <summary>The two labels that the targets can have, and the rule that the fitted model uses to pick one.</summary>
    LabelRule LabelRule { get; }

    /// <summary>Fits a fresh model from rows of features and one label per row. Inputs are borrowed.</summary>
    /// <exception cref="ArgumentException">The data have the wrong shape, a feature is not valid, a target is not one of
    /// the two labels, or all the targets have the same label.</exception>
    TModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
        CancellationToken cancellationToken = default);
}
