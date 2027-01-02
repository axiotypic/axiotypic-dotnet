// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Explainability;

/// <summary>How the contributions in a <see cref="ShapResult"/> were calculated.</summary>
/// <remarks>An exact method gives the average over all input orders up to rounding. This is a
/// property of the explanation. Assess predictive accuracy separately on new observations.</remarks>
public enum ShapMethod
{
    /// <summary>Exact values from the mean score for every subset of inputs.</summary>
    /// <remarks>With p inputs after grouping, enumeration considers 2^p subsets. Each additional
    /// input doubles that count. The methods <see cref="Shap.Exact"/> and <see cref="Shap.ExactBinary"/>
    /// allow up to 30 inputs, subject to the work and storage limits.</remarks>
    Exact,

    /// <summary>Exact values from fitted slopes and reference means on the fitted feature scale.</summary>
    /// <remarks>Use <see cref="Shap.Linear"/> for least squares and ridge regression or
    /// <see cref="Shap.LinearBinary"/> for logistic regression on the log odds scale.</remarks>
    Linear,

    /// <summary>Estimates from randomly sampled input orders, each paired with its reverse.</summary>
    /// <remarks>See <see cref="ShapResult.PairCount"/> and <see cref="ShapResult.StandardErrors"/>.</remarks>
    Permutation,

    /// <summary>Exact contributions from walking fitted trees, averaged over the reference rows.</summary>
    /// <remarks>The <c>Axiotypic.MachineLearning.Trees</c> package returns this method from
    /// <c>TreeShap.Exact</c> and <c>TreeShap.ExactBinary</c>. See <see cref="ShapResult.NodeVisits"/> for the work done.</remarks>
    Tree,
}
