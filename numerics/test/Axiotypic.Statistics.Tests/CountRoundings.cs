// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>
/// Bounds the rounding in the probability of a count, in steps of 2⁻⁵³ relative to the probability. The exponent of the
/// probability adds, for each cell of a table, the expected count less the count and the count times the logarithm of
/// their ratio. Each of these two parts rounds about twice, and what they lose does not cancel when they do.
/// </summary>
internal static class CountRoundings
{
    /// <summary>
    /// Gets the steps to allow a hypergeometric count, where the four cells share two pairs of totals.
    /// </summary>
    public static double Hypergeometric(HypergeometricDistribution distribution, int k)
    {
        double population = distribution.Population;
        double[] rows = [distribution.Successes, population - distribution.Successes];
        double[] columns = [distribution.Draws, population - distribution.Draws];
        double[] cells =
            [k, rows[0] - k, columns[0] - k, population - distribution.Successes - distribution.Draws + k];
        return Steps(cells.Select((count, i) => (count, rows[i / 2] * columns[i % 2] / population)));
    }

    /// <summary>Gets the steps to allow one of the two counts of fair trials.</summary>
    public static double FairTrials(int trials, int k) => Binomial(trials, 0.5, k);

    /// <summary>Gets the steps to allow a binomial count, whose cells are the successes and the failures.</summary>
    public static double Binomial(int trials, double probability, int k) =>
        Steps([(k, trials * probability), (trials - k, trials * (1.0 - probability))]);

    /// <summary>Gets the error to allow in a probability, given the steps.</summary>
    public static double Allowed(double probability, double steps) => steps * (1.0 / (1L << 53)) * probability;

    private static double Steps(IEnumerable<(double Count, double Expected)> cells) =>
        64.0 + (2.0 * cells.Sum(cell => Math.Abs(cell.Expected - cell.Count)
            + (cell.Count > 0.0 ? cell.Count * Math.Abs(Math.Log(cell.Expected / cell.Count)) : 0.0)));
}
