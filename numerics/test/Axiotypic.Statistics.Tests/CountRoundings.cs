// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>
/// Bounds the rounding in the probability of a count, in steps of 2⁻⁵³ relative to the probability. The exponent of the
/// probability adds, for each cell of a table, the expected count less the count and the count times the logarithm of
/// their ratio. Each of these two parts rounds about twice, and what they lose does not cancel when they do.
/// </summary>
internal static class CountRoundings
{
    private const double LeastSteps = 64.0;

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

    /// <summary>
    /// Gets the steps to allow the probability of a negative binomial count. That of zero is a power of the probability of a
    /// success, and has no cells.
    /// </summary>
    public static double NegativeBinomial(NegativeBinomialDistribution distribution, int k) =>
        k == 0 ? LeastSteps : BetaFront(distribution, k);

    /// <summary>
    /// Gets the steps to allow each tail at a negative binomial count. The beta function for a tail has one more than the
    /// count as its shape.
    /// </summary>
    public static double NegativeBinomialTail(NegativeBinomialDistribution distribution, int k) =>
        k == 0 ? LeastSteps : BetaFront(distribution, k + 1.0);

    /// <summary>Gets the error to allow in a probability, given the steps.</summary>
    public static double Allowed(double probability, double steps) => steps * (1.0 / (1L << 53)) * probability;

    /// <summary>
    /// Gets the steps to allow the leading factor of the beta function for a precision and another shape. These are the two
    /// cells, and the mean and the precision give the ratio in which to expect them. The two parts of a cell cancel only if
    /// it is further than half of itself from what to expect, because a series gives their difference when it is closer.
    /// </summary>
    /// <remarks>
    /// The series multiplies the relative rounding of its argument by up to 2.6. Five roundings give that argument here, and
    /// one gives it for a Poisson count, which the reference tests allow four steps for each unit of the exponent. So allow
    /// eight here. If all the roundings had the same sign, about 20 would be possible.
    /// </remarks>
    private static double BetaFront(NegativeBinomialDistribution distribution, double shape)
    {
        var (mean, precision) = (distribution.Mean, distribution.Precision);
        var scale = (shape + precision) / (mean + precision);
        return LeastSteps + StepsOfCell(shape, mean / shape * scale) + StepsOfCell(precision, scale);

        static double StepsOfCell(double count, double ratio)
        {
            return Math.Abs(ratio - 1.0) > 0.5
                ? 2.0 * count * (Math.Abs(ratio - 1.0) + Math.Abs(Math.Log(ratio)))
                : 8.0 * count * GammaFunctions.Deviance(ratio - 1.0, ratio);
        }
    }

    private static double Steps(IEnumerable<(double Count, double Expected)> cells) =>
        LeastSteps + (2.0 * cells.Sum(cell => Math.Abs(cell.Expected - cell.Count)
            + (cell.Count > 0.0 ? cell.Count * Math.Abs(Math.Log(cell.Expected / cell.Count)) : 0.0)));
}
