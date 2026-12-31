// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Whether a linear function of the coefficients has a finite estimate when some fitted counts are zero.</summary>
public enum BoundaryEstimateStatus
{
    /// <summary>The cells with positive fitted counts determine the function, so it has one finite value.</summary>
    Finite,
    /// <summary>The function needs the log of a fitted count of zero, so it has no finite estimate.</summary>
    /// <remarks>
    /// An example is a log odds ratio with one forced zero. It goes to plus or minus infinity as the likelihood rises to its
    /// limit. A function that needs more than one forced zero can depend on how the coefficients approach that limit.
    /// </remarks>
    Divergent,
    /// <summary>The columns of the model repeat each other, so even positive counts in every possible cell would not determine
    /// the function.</summary>
    NotEstimable,
}
