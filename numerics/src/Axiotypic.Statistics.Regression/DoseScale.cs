// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>The scale on which <see cref="InverseResponse.Delta"/> puts the same distance on each side of the
/// estimate.</summary>
/// <remarks>The two choices give different intervals, so a report must name the one that it uses.</remarks>
public enum DoseScale
{
    /// <summary>The transformed doses of the model, such as their logarithms. The limits are then turned back into
    /// doses.</summary>
    /// <remarks>For a log dose, the interval stays positive and has the same ratio on each side.</remarks>
    Transformed,

    /// <summary>The doses themselves.</summary>
    /// <remarks>The transform is replaced by a straight line at the estimate. A long interval can then reach impossible
    /// doses, so it ends where the doses do.</remarks>
    Original,
}
