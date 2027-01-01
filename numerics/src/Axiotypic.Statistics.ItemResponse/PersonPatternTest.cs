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
/// A test with few different items has few patterns of answers, and some of them have the same sum. There the chance of a sum this
/// small comes from a count of every pattern. A longer test has too many. Its chance comes from the formula of Barndorff-Nielsen
/// (https://doi.org/10.1093/biomet/73.2.307), which joins the likelihood ratio for u with the distance of the best u from 0. A
/// normal curve would give far too many small values. The ability is not known, so the result is the average over the posterior.
/// </para>
/// </remarks>
internal sealed class PersonPatternTest(int capacity, AbilityPrior prior)
{
    // No p-value is above 1, so the abilities left out cannot change the average by more than this share of it.
    private const double LeastShare = 1e-10;

    // Two values this close, as a share of their size, differ only by rounding or by the last steps of a fit.
    private const double LeastSpread = 1e-9;

    // The formula divides by the root of the likelihood ratio, so rounding spoils it near 0. Take its limit there.
    private const double SmallRoot = 3e-5;

    private const int MostSteps = 100;

    private readonly double[] _logOdds = new double[capacity];
    private readonly double[] _directions = new double[capacity];

    // Identical items form a group. Each group has the place of its first item, its size and its number of yes answers.
    private readonly int[] _starts = new int[capacity];
    private readonly int[] _sizes = new int[capacity];
    private readonly int[] _found = new int[capacity];
    private readonly double[] _groupLogOdds = new double[capacity];
    private readonly double[] _groupDirections = new double[capacity];
    private readonly PersonPatternCounter _counter = new();
    private int _groupCount;
    private bool _isCounted;

    /// <summary>Gets the answers to test. The caller fills it, and then calls <see cref="Prepare"/> or <see cref="Run"/>.</summary>
    internal AbilityLikelihood Likelihood { get; } = new(capacity);

    /// <summary>Gets the size and the p-value, each of which can be NaN.</summary>
    internal (double Agreement, double PValue) Run(CancellationToken cancellationToken)
    {
        // With one difficulty, a change of ability copies any multiple of the log odds.
        if (Likelihood.Count < 2 || AreEqual(Likelihood.Easiest, Likelihood.Hardest))
        {
            return (double.NaN, double.NaN);
        }

        Prepare();
        return (GetAgreement(cancellationToken), GetPValue(cancellationToken));
    }

    /// <summary>Puts the answers in order and finds the identical items.</summary>
    /// <returns>Whether the test counts every pattern.</returns>
    internal bool Prepare()
    {
        Likelihood.Sort();
        var slopes = Likelihood.Slopes;
        var difficulties = Likelihood.Difficulties;
        _groupCount = 0;
        for (var i = 0; i < slopes.Length; i++)
        {
            if (i == 0 || !AreEqual(difficulties[i], difficulties[_starts[_groupCount - 1]])
                || !AreEqual(Math.Abs(slopes[i]), Math.Abs(slopes[_starts[_groupCount - 1]])))
            {
                (_starts[_groupCount], _sizes[_groupCount], _found[_groupCount]) = (i, 0, 0);
                _groupCount++;
            }

            _sizes[_groupCount - 1]++;
            _found[_groupCount - 1] += slopes[i] > 0 ? 1 : 0;
        }

        _isCounted = _counter.TryPrepare(_sizes.AsSpan(0, _groupCount));
        return _isCounted;
    }

    /// <summary>Gets the chance of a sum this small or smaller at one ability.</summary>
    internal double GetPValueAt(double ability)
    {
        SetAbility(ability);
        var logChance = 0.0;
        var (isLargest, isSmallest) = (true, true);
        for (var i = 0; i < Likelihood.Count; i++)
        {
            // The sum is largest if the answer is a yes wherever g is positive, and smallest if it is a no there. Where g is 0,
            // either answer gives the same sum.
            var isYes = Likelihood.Slopes[i] > 0;
            if (_directions[i] != 0)
            {
                isLargest &= isYes == _directions[i] > 0;
                isSmallest &= isYes != _directions[i] > 0;
                logChance += GetLogChance(_logOdds[i], isYes);
            }
        }

        // No other answers give a sum this small, apart from those ties.
        return isLargest ? 1 : isSmallest ? Math.Exp(logChance) : _isCounted ? GetCountedChance() : GetFormulaChance();
    }

    /// <summary>Works out the log odds of each answer, and the part g of them that ability cannot copy.</summary>
    private void SetAbility(double ability)
    {
        var slopes = Likelihood.Slopes;
        var difficulties = Likelihood.Difficulties;
        var (nearest, least) = (0, double.PositiveInfinity);
        for (var i = 0; i < slopes.Length; i++)
        {
            _logOdds[i] = Math.Abs(slopes[i]) * (ability - difficulties[i]);
            if (Math.Abs(_logOdds[i]) < least)
            {
                (nearest, least) = (i, Math.Abs(_logOdds[i]));
            }
        }

        // Far from the items the information is too small for a double, so take each as a share of the largest. An item can have
        // almost all of it. Its g is then the difference of two nearly equal numbers, unless the places start at that item.
        var (information, middle, spread) = (0.0, 0.0, 0.0);
        for (var i = 0; i < slopes.Length; i++)
        {
            var odds = Math.Exp(-Math.Abs(_logOdds[i]));
            var part = slopes[i] * slopes[i] * Math.Exp(least - Math.Abs(_logOdds[i])) / ((1 + odds) * (1 + odds));
            var place = difficulties[i] - difficulties[nearest];
            information += part;
            middle += part * place;
            spread += part * Math.Abs(place);
        }

        middle /= information;
        spread /= information;
        for (var i = 0; i < slopes.Length; i++)
        {
            // Rounding decides the sign of a g this small. Take it as 0, which is what it is if the places balance.
            var place = difficulties[i] - difficulties[nearest];
            var distance = middle - place;
            _directions[i] = Math.Abs(distance) <= LeastSpread * (spread + Math.Abs(place)) ? 0 : Math.Abs(slopes[i]) * distance;
        }
    }

    private double GetCountedChance()
    {
        var size = 0.0;
        for (var group = 0; group < _groupCount; group++)
        {
            _groupLogOdds[group] = _logOdds[_starts[group]];
            _groupDirections[group] = _directions[_starts[group]];
            size += _sizes[group] * Math.Abs(_groupDirections[group]);
        }

        return _counter.GetChance(_groupDirections.AsSpan(0, _groupCount), _groupLogOdds.AsSpan(0, _groupCount),
            _found.AsSpan(0, _groupCount), LeastSpread * size);
    }

    /// <summary>Gets the chance at the ability that was set last from the formula.</summary>
    private double GetFormulaChance()
    {
        var (sum, variance, third) = (0.0, 0.0, 0.0);
        for (var i = 0; i < Likelihood.Count; i++)
        {
            var (yes, no) = GetChances(_logOdds[i]);
            var part = _directions[i] * _directions[i] * yes * no;
            sum += _directions[i] * (Likelihood.Slopes[i] > 0 ? no : -yes);
            variance += part;
            third += part * _directions[i] * (no - yes);
        }

        // So far from every item, the model is certain of each answer.
        if (!(variance > 0))
        {
            return sum < 0 ? 0 : 1;
        }

        var (best, precision) = FindBest(sum / variance, variance);
        var ratio = 0.0;
        for (var i = 0; i < Likelihood.Count; i++)
        {
            ratio += GetLogRise(_logOdds[i], best * _directions[i], Likelihood.Slopes[i] > 0);
        }

        ratio = Math.Max(ratio, 0);
        var root = Math.Sign(best) * Math.Sqrt(2 * ratio);
        var skewness = third / (variance * Math.Sqrt(variance));
        var adjusted = Math.Abs(root) < SmallRoot
            ? root + skewness / 6
            : root + Math.Log(best * Math.Sqrt(precision) / root) / root;

        // By the bound of Chernoff, the chance of a sum at least this far out on its side is at most e^−ratio. The formula can break
        // this if almost no other answers give a sum that is further out.
        var chance = NormalDistribution.Standard.CumulativeProbability(adjusted);
        return best < 0 ? Math.Min(chance, Math.Exp(-ratio)) : Math.Max(chance, -Math.Exp(-ratio) + 1);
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
        var nodes = AbilityEstimator.GetPosterior(Likelihood, prior, GetNodesPerError(), cancellationToken);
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

        // These answers are among those that give a sum this small, so the chance is at least theirs. So are any others with as many
        // yes answers in each group of identical items. The formula does not know this. It matters far from the items, where the
        // model expects one pattern above all others.
        return Math.Min(Math.Max(average, these), 1);
    }

    /// <summary>Gets the number of steps in ability per typical error.</summary>
    /// <remarks>
    /// The formula is smooth, so two steps are enough. The count jumps where two patterns change places. Each jump is smaller if
    /// there are more patterns. With these steps, a p-value below 0.1 was within 2% of its value with 200 steps, in 1,800 simulated
    /// people for each of 11 kinds of test with 3 to 40 items.
    /// </remarks>
    private int GetNodesPerError() => !_isCounted ? 2 : _counter.LongestList > 32 ? 4 : 8;

    /// <summary>Gets the chance of these numbers of yes answers in the groups at one ability.</summary>
    private double GetChanceAt(double ability)
    {
        var logChance = 0.0;
        for (var group = 0; group < _groupCount; group++)
        {
            var (start, size, found) = (_starts[group], _sizes[group], _found[group]);
            var logOdds = Math.Abs(Likelihood.Slopes[start]) * (ability - Likelihood.Difficulties[start]);
            logChance += GetLogChoices(size, found);
            logChance += found > 0 ? found * GetLogChance(logOdds, isYes: true) : 0;
            logChance += found < size ? (size - found) * GetLogChance(logOdds, isYes: false) : 0;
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

    /// <summary>Gets the logarithm of the number of ways to choose some of the items in a group.</summary>
    internal static double GetLogChoices(int size, int chosen) => chosen == 0 || chosen == size ? 0
        : GammaFunctions.LogGamma(size + 1) - GammaFunctions.LogGamma(chosen + 1) - GammaFunctions.LogGamma(size - chosen + 1);

    internal static double GetLogChance(double logOdds, bool isYes)
    {
        var signed = isYes ? logOdds : -logOdds;
        return Math.Min(signed, 0) - Math.Log(1 + Math.Exp(-Math.Abs(signed)));
    }

    /// <summary>Says whether two item values are the same, apart from rounding.</summary>
    private static bool AreEqual(double first, double second) =>
        Math.Abs(first - second) <= LeastSpread * Math.Max(1, Math.Max(Math.Abs(first), Math.Abs(second)));
}
