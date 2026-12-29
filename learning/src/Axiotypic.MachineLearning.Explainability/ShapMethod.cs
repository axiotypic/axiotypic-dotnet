// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Explainability;

/// <summary>How the contributions were calculated.</summary>
public enum ShapMethod
{
    /// <summary>Every subset of inputs, averaged over all supplied reference rows.</summary>
    Exact,

    /// <summary>Exact values from fitted slopes and reference means on the fitted feature scale.</summary>
    Linear,

    /// <summary>Sampled orders, each paired with its reverse.</summary>
    Permutation,

    /// <summary>Exact tree contributions averaged over the supplied reference rows.</summary>
    Tree,
}
