// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Tests whether the answers of one person follow the difficulty of the items.</summary>
/// <remarks>
/// <para>
/// Suppose that the log odds of each answer are off by a multiple of themselves, e + u·e. A negative u makes easy items harder and
/// hard ones easier. The test asks whether the answers favor a negative u. A change of ability moves the log odds by a multiple of
/// the slopes a. So the test takes the part g of e that no such change can copy, which is e − m·a. Here m is the average of e / a
/// with the information of each item as its weight. The sum of g·(answer − chance) is then the statistic of Snijders
/// (https://doi.org/10.1007/BF02294437).
/// </para>
/// <para>
/// The chance of a smaller sum comes from the formula of Barndorff-Nielsen (https://doi.org/10.1093/biomet/73.2.307). It joins
/// the likelihood ratio for u with the distance of the best u from 0. A normal curve would give far too many small values in a
/// short test. The ability is not known, so the result is the average over the posterior.
/// </para>
/// </remarks>
internal sealed class PersonPatternTest(int capacity, AbilityPrior prior)
{
    // No p-value is above 1, so the abilities left out cannot change the average by more than this share of it.
    private const double LeastShare = 1e-10;

    // Two difficulties this close, as a share of their size, differ only by rounding.
    private const double LeastSpread = 1e-9;

    // The formula divides by the root of the likelihood ratio, so rounding spoils it near 0. Take its limit there.
    private const double SmallRoot = 3e-5;

    private const int MostSteps = 100;

    private readonly double[] _logOdds = new double[capacity];
    private readonly double[] _directions = new double[capacity];

    /// <summary>Gets the answers to test. The caller fills it.</summary>
    internal AbilityLikelihood Likelihood { get; } = new(capacity);

    /// <summary>Gets the size and the p-value, each of which can be NaN.</summary>
    internal (double Agreement, double PValue) Run(CancellationToken cancellationToken)
    {
        // With one difficulty, a change of ability copies any multiple of the log odds.
        var largest = Math.Max(1, Math.Max(Math.Abs(Likelihood.Easiest), Math.Abs(Likelihood.Hardest)));
        if (Likelihood.Count < 2 || Likelihood.Hardest - Likelihood.Easiest <= LeastSpread * largest)
        {
            return (double.NaN, double.NaN);
        }

        return (GetAgreement(cancellationToken), GetPValue(cancellationToken));
    }

    /// <summary>Gets the chance of a sum this small or smaller at one ability.</summary>
    internal double GetPValueAt(double ability)
    {
        var count = Likelihood.Count;
        var slopes = Likelihood.Slopes;
        var difficulties = Likelihood.Difficulties;
        var (information, weighted) = (0.0, 0.0);
        for (var i = 0; i < count; i++)
        {
            var slope = Math.Abs(slopes[i]);
            _logOdds[i] = slope * (ability - difficulties[i]);
            var (yes, no) = GetChances(_logOdds[i]);
            var part = slope * slope * yes * no;
            information += part;
            weighted += part * (ability - difficulties[i]);
        }

        // So far from every item, the model is certain of each answer.
        if (!(information > 0))
        {
            return 1;
        }

        // The sum is largest if the answer is a yes wherever g is positive, and smallest if it is a no there.
        var middle = weighted / information;
        var (sum, variance, third, logChance) = (0.0, 0.0, 0.0, 0.0);
        var (isLargest, isSmallest) = (true, true);
        for (var i = 0; i < count; i++)
        {
            var isYes = slopes[i] > 0;
            var direction = Math.Abs(slopes[i]) * (ability - difficulties[i] - middle);
            _directions[i] = direction;
            var (yes, no) = GetChances(_logOdds[i]);
            var part = direction * direction * yes * no;
            sum += direction * (isYes ? no : -yes);
            variance += part;
            third += part * direction * (no - yes);
            logChance += GetLogChance(_logOdds[i], isYes);
            if (direction != 0)
            {
                isLargest &= isYes == direction > 0;
                isSmallest &= isYes != direction > 0;
            }
        }

        if (isLargest || !(variance > 0))
        {
            return 1;
        }

        // No other answers give a sum this small.
        if (isSmallest)
        {
            return Math.Exp(logChance);
        }

        var (best, precision) = FindBest(sum / variance, variance);
        var ratio = 0.0;
        for (var i = 0; i < count; i++)
        {
            var isYes = slopes[i] > 0;
            ratio += GetLogRise(_logOdds[i], best * _directions[i], isYes);
        }

        var root = Math.Sign(best) * Math.Sqrt(2 * Math.Max(ratio, 0));
        var skewness = third / (variance * Math.Sqrt(variance));
        var adjusted = Math.Abs(root) < SmallRoot
            ? root + skewness / 6
            : root + Math.Log(best * Math.Sqrt(precision) / root) / root;
        return NormalDistribution.Standard.CumulativeProbability(adjusted);
    }

    /// <summary>Finds the u that makes the answers most likely, and the information about it there.</summary>
    private (double Best, double Information) FindBest(double start, double variance)
    {
        // The derivative of the log likelihood falls as u rises. Take Newton steps, and halve or double where one goes too far.
        var tolerance = 1e-14 * Math.Sqrt(variance);
        var (lower, upper) = (double.NegativeInfinity, double.PositiveInfinity);
        var best = start;
        for (var step = 0; ; step++)
        {
            var (slope, information) = (0.0, 0.0);
            for (var i = 0; i < Likelihood.Count; i++)
            {
                var (yes, no) = GetChances(_logOdds[i] + best * _directions[i]);
                slope += _directions[i] * (Likelihood.Slopes[i] > 0 ? no : -yes);
                information += _directions[i] * _directions[i] * yes * no;
            }

            if (Math.Abs(slope) <= tolerance || step == MostSteps)
            {
                return (best, information);
            }

            (lower, upper) = slope > 0 ? (best, upper) : (lower, best);
            var next = best + slope / information;
            if (!(next > lower && next < upper))
            {
                next = double.IsInfinity(lower) ? 2 * Math.Min(upper, -1) : double.IsInfinity(upper) ? 2 * Math.Max(lower, 1)
                    : (lower + upper) / 2;
            }

            if (next == best)
            {
                return (best, information);
            }

            best = next;
        }
    }

    private double GetPValue(CancellationToken cancellationToken)
    {
        // Start with the heaviest weights, and stop when the rest cannot matter.
        var nodes = AbilityEstimator.GetPosterior(Likelihood, prior, cancellationToken);
        Array.Sort(nodes, (first, second) => second.Weight.CompareTo(first.Weight));
        var left = new double[nodes.Length + 1];
        for (var node = nodes.Length - 1; node >= 0; node--)
        {
            left[node] = left[node + 1] + nodes[node].Weight;
        }

        var (average, these) = (0.0, 0.0);
        for (var node = 0; node < nodes.Length && left[node] > LeastShare * average; node++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            average += nodes[node].Weight * GetPValueAt(nodes[node].Ability);
            these += nodes[node].Weight * GetChanceAt(nodes[node].Ability);
        }

        // These answers are among those that give a sum this small, so the chance is at least theirs. The formula does not know
        // this. It matters far from the items, where the model expects one pattern above all others.
        return Math.Min(Math.Max(average, these), 1);
    }

    /// <summary>Gets the chance of exactly these answers at one ability.</summary>
    private double GetChanceAt(double ability)
    {
        var logChance = 0.0;
        for (var i = 0; i < Likelihood.Count; i++)
        {
            var slope = Likelihood.Slopes[i];
            logChance += GetLogChance(Math.Abs(slope) * (ability - Likelihood.Difficulties[i]), slope > 0);
        }

        return Math.Exp(logChance);
    }

    private double GetAgreement(CancellationToken cancellationToken)
    {
        if (!Likelihood.HasPeak)
        {
            return double.NaN;
        }

        var (ability, _) = AbilityEstimator.GetWeightedLikelihood(Likelihood, cancellationToken);
        var average = 0.0;
        for (var i = 0; i < Likelihood.Count; i++)
        {
            _logOdds[i] = Math.Abs(Likelihood.Slopes[i]) * (ability - Likelihood.Difficulties[i]);
            average += _logOdds[i] / Likelihood.Count;
        }

        // Both slopes have the same denominator, so leave it out.
        var (found, expected) = (0.0, 0.0);
        for (var i = 0; i < Likelihood.Count; i++)
        {
            var distance = _logOdds[i] - average;
            found += Likelihood.Slopes[i] > 0 ? distance : 0;
            expected += GetChances(_logOdds[i]).Yes * distance;
        }

        var agreement = found / expected;
        return expected > 0 && double.IsFinite(agreement) ? agreement : double.NaN;
    }

    /// <summary>Gets the chance of a yes and of a no. Each keeps its digits when it is close to 0.</summary>
    private static (double Yes, double No) GetChances(double logOdds)
    {
        var odds = Math.Exp(-Math.Abs(logOdds));
        var (likely, unlikely) = (1 / (1 + odds), odds / (1 + odds));
        return logOdds > 0 ? (likely, unlikely) : (unlikely, likely);
    }

    /// <summary>Gets how much the log of the chance of an answer rises if the log odds change.</summary>
    private static double GetLogRise(double logOdds, double change, bool isYes)
    {
        // The rises almost cancel if the changes are small, so do not take one from the difference of two logs.
        var gain = isYes ? change : -change;
        var (yes, no) = GetChances(logOdds);
        return Math.Abs(gain) < 1
            ? -GammaFunctions.LogOnePlus((isYes ? no : yes) * GammaFunctions.ExpMinusOne(-gain))
            : GetLogChance(logOdds + change, isYes) - GetLogChance(logOdds, isYes);
    }

    private static double GetLogChance(double logOdds, bool isYes)
    {
        var signed = isYes ? logOdds : -logOdds;
        return Math.Min(signed, 0) - Math.Log(1 + Math.Exp(-Math.Abs(signed)));
    }
}
