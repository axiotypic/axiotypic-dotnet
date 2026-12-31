// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Ways to turn a person's answers into a score on the ability scale.</summary>
/// <remarks>
/// The population of the items has a mean ability of 0 and a standard deviation of 1. The methods differ most for people
/// far from its average. The first two start from <see cref="ItemBank.Prior"/>, the spread of ability in the population.
/// The other two use the answers alone.
/// </remarks>
public enum ScoreMethod
{
    /// <summary>The mean of the posterior, which is what the prior and the answers together say about ability.</summary>
    /// <remarks>
    /// It always exists and has a small typical error in the population. It pulls a person who is far from the average
    /// toward it. The error is the standard deviation of the posterior.
    /// </remarks>
    PosteriorMean = 0,

    /// <summary>The most likely ability under the prior and the answers. This is the highest point of the posterior.</summary>
    /// <remarks>
    /// It always exists, and it also pulls people toward the average. The error comes from how sharply the posterior curves
    /// at its highest point.
    /// </remarks>
    PosteriorMode = 1,

    /// <summary>The weighted likelihood estimate, which corrects most of the bias of maximum likelihood.</summary>
    /// <remarks>
    /// It exists for anyone with at least one answer, even if every answer is a yes. It does not pull people toward the
    /// average. The error is one over the square root of the information at the score.
    /// This is the estimate of <see href="https://doi.org/10.1007/BF02294627">Warm (1989)</see>. For these items it is the
    /// highest point of the likelihood times the square root of the information.
    /// </remarks>
    WeightedLikelihood = 2,

    /// <summary>The ability that makes the answers most likely.</summary>
    /// <remarks>
    /// It has no finite value for a person who answers every item with a yes, or every item with a no.
    /// <see cref="AbilityScore.HasValue"/> is then <see langword="false"/>. The error is one over the square root of the
    /// information at the score.
    /// </remarks>
    MaximumLikelihood = 3,
}
