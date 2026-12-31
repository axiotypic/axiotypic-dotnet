// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>
/// What the expected answers to one item say about its slope and intercept, as if each person's ability were known.
/// </summary>
/// <remarks>
/// <paramref name="Value"/> is a log likelihood. The two gradients are its first derivatives. The three information values
/// are its second derivatives, with the sign changed.
/// </remarks>
internal readonly record struct ItemSums(double Value, double SlopeGradient, double InterceptGradient,
    double SlopeInformation, double CrossInformation, double InterceptInformation)
{
    /// <param name="abilities">The ability at each node.</param>
    /// <param name="counts">The expected number of people at each node who answered the item.</param>
    /// <param name="yesCount">The number of people who said yes.</param>
    /// <param name="abilitySum">The sum of the mean abilities of those people.</param>
    /// <param name="slope">The slope of the item.</param>
    /// <param name="intercept">The intercept of the item.</param>
    internal static ItemSums Create(ReadOnlySpan<double> abilities, ReadOnlySpan<double> counts, int yesCount,
        double abilitySum, double slope, double intercept)
    {
        var value = slope * abilitySum + intercept * yesCount;
        var (yes, yesTimesAbility) = (0.0, 0.0);
        var (slopes, cross, intercepts) = (0.0, 0.0, 0.0);
        for (var node = 0; node < counts.Length; node++)
        {
            var count = counts[node];
            if (count == 0)
            {
                continue;
            }

            var ability = abilities[node];
            var logOdds = slope * ability + intercept;
            var odds = Math.Exp(-Math.Abs(logOdds));
            var expected = count * (logOdds > 0 ? 1 : odds) / (1 + odds);
            yes += expected;
            yesTimesAbility += expected * ability;
            var spread = count * odds / ((1 + odds) * (1 + odds));
            intercepts += spread;
            cross += spread * ability;
            slopes += spread * ability * ability;
            value -= count * (Math.Max(logOdds, 0) + double.LogP1(odds));
        }

        return new ItemSums(value, abilitySum - yesTimesAbility, yesCount - yes, slopes, cross, intercepts);
    }
}
