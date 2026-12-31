// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>Combines the rates of several groups, such as age groups, with weights from a standard population.</summary>
/// <remarks>
/// Deaths in childbirth are more common among older mothers. If mothers are older in one year than in another, the plain
/// rates differ even when the risk at each age is the same. Standardized rates give both years the same mix of ages, so
/// that the mix cannot explain a difference between them.
/// </remarks>
public static class StandardizedRate
{
    /// <summary>
    /// Returns the directly standardized rate: the average of the rates of the groups, weighted by the standard
    /// population.
    /// </summary>
    /// <remarks>
    /// The three spans describe the same groups in the same order. The method cannot check the order.
    /// The counts are assumed to be independent and to have Poisson distributions. The populations and weights are taken
    /// as known.
    /// A group with a weight of 0 changes nothing, and can have a population of 0 if it has no events. A share of the
    /// result too small for a <see cref="double"/> counts as 0.
    /// </remarks>
    /// <param name="counts">The number of events in each group.</param>
    /// <param name="populations">
    /// The people, births or time in which the events of each group could happen. The rate is per unit of this. For a
    /// rate per 100,000 births, multiply the result by 100,000.
    /// </param>
    /// <param name="weights">
    /// The size of each group in the standard population, or its share. Only their proportions matter. Use the same
    /// weights for all the rates that you compare.
    /// </param>
    /// <exception cref="ArgumentException">There are no groups, or the spans differ in length.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A count is negative. A population or a weight is negative, missing or infinite. All the weights are 0. A group
    /// with a weight or an event has no population, or a population too small for its weight.
    /// </exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// // Deaths in childbirth in the United States in 2022, of women under 25, of 25 to 39 and of 40 or over.
    /// var rate = StandardizedRate.Direct(
    ///     counts: [113, 578, 126],
    ///     populations: [784_299, 2_738_802, 144_657],
    ///     weights: [907_782, 2_756_974, 126_956]); // The births in 2018
    /// var perHundredThousand = 1e5 * rate.Rate; // About 21.7. The plain rate is 22.3.
    /// var (lower, upper) = rate.GetConfidenceInterval(); // About 20.2 to 23.3 per 100,000
    /// </code>
    /// </example>
    public static StandardizedRateResult Direct(
        ReadOnlySpan<int> counts, ReadOnlySpan<double> populations, ReadOnlySpan<double> weights)
    {
        Validate(counts, populations, weights);

        // Dividing by the largest weight first keeps the total within range.
        var largestWeight = 0.0;
        foreach (var weight in weights)
            largestWeight = Math.Max(largestWeight, weight);
        var total = 0.0;
        foreach (var weight in weights)
            total += weight / largestWeight;

        // One event in group i adds perEvent[i] to the rate.
        var perEvent = new double[counts.Length];
        var largest = 0.0;
        var largestSeen = 0.0;
        for (var i = 0; i < counts.Length; i++)
        {
            if (weights[i] == 0)
                continue;

            perEvent[i] = weights[i] / largestWeight / total / populations[i];
            if (!double.IsFinite(perEvent[i]))
            {
                throw new ArgumentOutOfRangeException(nameof(populations), populations[i],
                    $"The population at index {i} is too small for its weight.");
            }

            largest = Math.Max(largest, perEvent[i]);
            if (counts[i] > 0)
                largestSeen = Math.Max(largestSeen, perEvent[i]);
        }

        // Relative to the largest contribution with an event, neither sum can overflow or round to zero.
        var sum = 0.0;
        var squares = 0.0;
        if (largestSeen > 0)
        {
            for (var i = 0; i < counts.Length; i++)
            {
                // A group without events can be so much larger that its square is infinite.
                if (counts[i] == 0)
                    continue;

                var relative = perEvent[i] / largestSeen;
                sum += relative * counts[i];
                squares += relative * relative * counts[i];
            }
        }

        return new StandardizedRateResult(sum, squares, largestSeen, largest);
    }

    private static void Validate(
        ReadOnlySpan<int> counts, ReadOnlySpan<double> populations, ReadOnlySpan<double> weights)
    {
        if (counts.IsEmpty)
            throw new ArgumentException("There must be at least one group.", nameof(counts));
        if (populations.Length != counts.Length)
            throw new ArgumentException("There must be one population for each count.", nameof(populations));
        if (weights.Length != counts.Length)
            throw new ArgumentException("There must be one weight for each count.", nameof(weights));

        var hasWeight = false;
        for (var i = 0; i < counts.Length; i++)
        {
            if (counts[i] < 0)
                throw new ArgumentOutOfRangeException(nameof(counts), counts[i], $"The count at index {i} is negative.");
            if (!(populations[i] >= 0 && double.IsFinite(populations[i])))
            {
                throw new ArgumentOutOfRangeException(nameof(populations), populations[i],
                    $"The population at index {i} must be finite and not negative.");
            }

            if (!(weights[i] >= 0 && double.IsFinite(weights[i])))
            {
                throw new ArgumentOutOfRangeException(nameof(weights), weights[i],
                    $"The weight at index {i} must be finite and not negative.");
            }

            if (populations[i] == 0 && (weights[i] > 0 || counts[i] > 0))
            {
                throw new ArgumentOutOfRangeException(nameof(populations), populations[i],
                    $"The group at index {i} has a weight or an event but no population.");
            }

            hasWeight |= weights[i] > 0;
        }

        if (!hasWeight)
            throw new ArgumentOutOfRangeException(nameof(weights), "At least one weight must be above 0.");
    }
}
