// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Which score is the best one.</summary>
/// <remarks>A metric does not say this itself.</remarks>
public enum BestScore
{
    /// <summary>The smallest, as for an error such as <c>Metrics.RootMeanSquaredError</c>.</summary>
    Smallest,

    /// <summary>The largest, as for <c>Metrics.RSquared</c>.</summary>
    Largest,
}
