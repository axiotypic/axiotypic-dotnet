// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>What the response and the weights of a <see cref="CategoricalWlsFit"/> were computed from.</summary>
/// <remarks>Each choice is a different approximation to a fit by maximum likelihood. They agree in large samples.</remarks>
public enum WlsReference
{
    /// <summary>Functions that the caller supplied, with their estimated variances.</summary>
    Functions,

    /// <summary>The observed counts. Each count that enters a log must be positive.</summary>
    ObservedCounts,

    /// <summary>The observed counts after the caller added a number to each.</summary>
    AdjustedCounts,

    /// <summary>The fitted counts of a larger model, which can be positive where an observed count is zero.</summary>
    LargerModel,

    /// <summary>A fit by maximum likelihood of another model, from which this fit takes one step.</summary>
    OneStep
}
