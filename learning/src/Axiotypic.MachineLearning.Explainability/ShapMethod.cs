// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Explainability;

/// <summary>How the contributions were calculated.</summary>
public enum ShapMethod
{
    /// <summary>Exact values from the mean score for every subset of inputs.</summary>
    /// <remarks>With p inputs after grouping, enumeration considers 2^p subsets.</remarks>
    Exact,

    /// <summary>Exact values from fitted slopes and reference means on the fitted feature scale.</summary>
    Linear,

    /// <summary>Estimates from randomly sampled input orders, each paired with its reverse.</summary>
    /// <remarks>See <see cref="ShapResult.PairCount"/> and <see cref="ShapResult.StandardErrors"/>.</remarks>
    Permutation,

    /// <summary>Exact contributions from walking fitted trees, averaged over the reference rows.</summary>
    /// <remarks>The Trees package reports the work in <see cref="ShapResult.NodeVisits"/>.</remarks>
    Tree,
}
