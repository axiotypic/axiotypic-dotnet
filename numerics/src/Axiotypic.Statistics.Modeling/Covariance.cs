// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>Covariance structure among the coefficients within a group.</summary>
public enum Covariance
{
    /// <summary>Allow all pairwise correlations.</summary>
    Unstructured,
    /// <summary>Separate scales with zero correlations.</summary>
    Diagonal,
}
