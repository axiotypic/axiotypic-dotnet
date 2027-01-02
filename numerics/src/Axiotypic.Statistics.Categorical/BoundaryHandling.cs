// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>What a fit does if the largest likelihood needs a fitted count of zero in a possible cell.</summary>
public enum BoundaryHandling
{
    /// <summary>Report a failure. The fit does not look for the cells responsible.</summary>
    Reject,
    /// <summary>Prove which cells are forced to zero with <see cref="SupportAnalysis"/>, then fit the model to the others.
    /// </summary>
    Extend,
}
