// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>
/// A test of two proportions that has not been run yet. It gives the chance that the test finds a difference between two
/// groups, and the size that a study needs.
/// </summary>
/// <remarks>
/// <para>
/// This plans <see cref="TwoWayTable.CompareProportions"/>, which compares two independent groups. A size is the number of
/// people, or other units, in each group. Both true proportions matter and not only their difference. A gain from 0.05 to
/// 0.10 is easier to find than one from 0.45 to 0.50, because proportions near a half vary more from sample to sample.
/// </para>
/// <para>
/// The calculation uses the binomial probabilities of the pairs of counts that the test finds significant. It omits
/// extreme counts with a total probability below 10⁻⁵⁹. The test itself uses a normal approximation, so its rate of
/// false positives can differ from the level. To get that rate, give <see cref="GetPower"/> two equal proportions.
/// </para>
/// <para>
/// Choose the proportions from other evidence or from what would matter in practice. Do not use the estimates of a study to
/// get the power of the same study. That number only restates the p-value. See Hoenig and Heisey,
/// <see href="https://doi.org/10.1198/000313001300339897">The abuse of power</see> (2001).
/// </para>
/// </remarks>
/// <example>
/// At present 41% of patients recover. A treatment that raises this to 62% would matter.
/// <code>
/// using Axiotypic.Statistics;
///
/// var test = PlannedProportionTest.TwoSample(pooled: true);
/// double power = test.GetPower(size: 80, first: 0.41, second: 0.62);          // 0.758
/// int? people = test.FindSize(target: 0.8, first: 0.41, second: 0.62).Size;   // 91 in each group
/// double falsePositives = test.GetPower(size: 80, first: 0.41, second: 0.41); // 0.047
/// </code>
/// In F#:
/// <code language="fsharp">
/// open Axiotypic.Statistics
///
/// let test = PlannedProportionTest.TwoSample(pooled = true)
/// let power = test.GetPower(80, 0.41, 0.62)           // 0.758
/// let people = test.FindSize(0.8, 0.41, 0.62).Size    // 91 in each group
/// let falsePositives = test.GetPower(80, 0.41, 0.41)  // 0.047
/// </code>
/// </example>
public sealed class PlannedProportionTest
{
    // A search stops when it has added up this many counts. That took about 20 seconds when it was measured.
    private const long MostSteps = 2_000_000_000L;

    // The statistic is significant from here outward, on both sides of zero.
    private readonly double _critical;

    private PlannedProportionTest(bool pooled, double level)
    {
        PlannedStudy.ValidateLevel(level);
        (IsPooled, Level) = (pooled, level);
        _critical = NormalDistribution.Standard.UpperQuantile(0.5 * level);
    }

    /// <summary>Gets whether the standard error comes from the two groups together.</summary>
    public bool IsPooled { get; }

    /// <summary>Gets the p-value at or below which the result counts as significant.</summary>
    public double Level { get; }

    /// <summary>
    /// Plans <see cref="TwoWayTable.CompareProportions"/>, which compares the proportions of two independent groups.
    /// </summary>
    /// <param name="pooled">Whether to estimate the standard error from the two groups together. Use the value that you will
    /// give to <see cref="TwoWayTable.CompareProportions"/>. The pooled test gives the same p-value as Pearson's chi-squared
    /// test of a two-by-two table without a continuity correction.</param>
    /// <param name="level">The significance level. A p-value at or below it counts as significant.</param>
    /// <exception cref="ArgumentOutOfRangeException">The level is not at least 1e-12 and below 0.5.</exception>
    public static PlannedProportionTest TwoSample(bool pooled, double level = 0.05)
    {
        return new PlannedProportionTest(pooled, level);
    }

    /// <summary>Gets the chance that the test is significant, in either direction.</summary>
    /// <remarks>If the two proportions are equal, this is the rate of false positives.</remarks>
    /// <param name="size">The number of people, or other units, in each group.</param>
    /// <param name="first">The true proportion in the first population.</param>
    /// <param name="second">The true proportion in the second population.</param>
    /// <exception cref="ArgumentOutOfRangeException">The size is less than one, or a proportion is not between 0 and 1.
    /// </exception>
    public double GetPower(int size, double first, double second)
    {
        Validate(size, nameof(size), first, second);
        return GetPowerUnchecked(size, first, second);
    }

    /// <summary>
    /// Gets the power, and what significant results would look like if the true proportions are the given ones.
    /// </summary>
    /// <param name="size">The number of people, or other units, in each group.</param>
    /// <param name="first">The true proportion in the first population.</param>
    /// <param name="second">The true proportion in the second population.</param>
    /// <exception cref="ArgumentOutOfRangeException">The size is less than one, or a proportion is not between 0 and 1.
    /// </exception>
    public PlannedProportionTestResult GetResult(int size, double first, double second)
    {
        Validate(size, nameof(size), first, second);
        var (power, above, below) = Evaluate(size, first, second, includeTails: true);
        var isDefined = first != second && power > 0.0;

        return new PlannedProportionTestResult
        {
            Test = ToString(),
            Size = size,
            Proportions = (first, second),
            IsPooled = IsPooled,
            Level = Level,
            Power = power,
            WrongSignRate = isDefined ? (first > second ? below : above).Probability / power : double.NaN,
            Exaggeration = isDefined
                ? (above.Excess + below.Excess) / size / power / Math.Abs(first - second)
                : double.NaN,
        };
    }

    /// <summary>
    /// Finds the smallest study in which the test finds a difference with the given chance, and from which every larger study
    /// does so too.
    /// </summary>
    /// <remarks>
    /// Counts are whole numbers, so the power can fall a little when a study grows. For proportions of 0.41 and 0.62, groups
    /// of 86, 87 and 88 have a power above 0.8, but groups of 89 and 90 do not. All larger groups do, so the size is 91. A
    /// search that stops at the first success would give 86, and three more people in each group would undo it.
    /// <para>
    /// The search does a limited amount of work, and <see cref="PlannedSize.Status"/> is
    /// <see cref="PlannedSizeStatus.Undecided"/> if that is not enough. It needs the most work for a target close to the
    /// level. With a level of 0.05 and up to a million people in each group, targets above 0.08 do not reach the limit. A
    /// target of 0.8 does not reach it for groups of up to 40 million.
    /// </para>
    /// </remarks>
    /// <param name="target">The chance of a significant result, such as 0.8.</param>
    /// <param name="first">The true proportion in the first population.</param>
    /// <param name="second">The true proportion in the second population.</param>
    /// <param name="largestSize">The largest size to consider.</param>
    /// <returns>The size and its power. If there is no size, <see cref="PlannedSize.Status"/> says why. The target is out of
    /// reach if the proportions are equal, or if they are 0 and 1 and the test is not pooled, because the test then has no
    /// standard error. If the largest size is too small, it can still reach the target itself, because a slightly larger
    /// study would not.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The target is not between the level and one, a proportion is not between
    /// 0 and 1, or the largest size is less than one.</exception>
    public PlannedSize FindSize(
        double target, double first, double second, int largestSize = PlannedStudy.DefaultLargestSize)
    {
        return FindSize(target, first, second, largestSize, MostSteps);
    }

    internal PlannedSize FindSize(double target, double first, double second, int largestSize, long mostSteps)
    {
        PlannedStudy.ValidateTarget(target, Level);
        Validate(largestSize, nameof(largestSize), first, second);

        // Without variation there is either no difference or, if the test is not pooled, no standard error.
        var hasVariation = first is > 0.0 and < 1.0 || second is > 0.0 and < 1.0;
        var isReachable = first != second && (IsPooled || hasVariation);
        var (status, size, probability) = Search(target, isReachable, first, second, largestSize, mostSteps);

        return new PlannedSize
        {
            Test = ToString(),
            Target = target,
            Proportions = (first, second),
            Status = status,
            Size = size,
            Probability = probability,
            Ceiling = isReachable ? 1.0 : hasVariation ? Level : 0.0,
            LargestSize = largestSize,
        };
    }

    /// <summary>Describes the test, its direction and its level.</summary>
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Two-sample z-test of proportions, {(IsPooled ? "pooled" : "unpooled")}, two-sided, level {Level}");
    }

    private static void Validate(int size, string sizeName, double first, double second)
    {
        if (size < 1)
        {
            throw new ArgumentOutOfRangeException(sizeName, size, "The size must be at least one.");
        }

        ValidateProportion(first, nameof(first));
        ValidateProportion(second, nameof(second));
    }

    private static void ValidateProportion(double value, string name)
    {
        if (value is not (>= 0.0 and <= 1.0))
        {
            throw new ArgumentOutOfRangeException(name, value, "The proportion must be between 0 and 1.");
        }
    }

    private (PlannedSizeStatus Status, int? Size, double Probability) Search(
        double target, bool isReachable, double first, double second, int largestSize, long mostSteps)
    {
        var atLargest = GetPowerUnchecked(largestSize, first, second);
        if (!isReachable)
        {
            return (PlannedSizeStatus.OutOfReach, null, atLargest);
        }

        if (atLargest < target)
        {
            return (PlannedSizeStatus.LargestSizeTooSmall, null, atLargest);
        }

        var stepsLeft = mostSteps;

        // The bound shows that every study from the settled size up reaches the target. If that size is above the largest
        // one, check the sizes between them first, from below. A caller can allow only a size far too small, and one of the
        // next few then fails.
        var settled = FindSettledSize(target, first, second);
        for (var next = largestSize + 1L; next < (settled ?? (int.MaxValue + 1L)); next++)
        {
            if (!TryGetPower((int)next, out var power))
            {
                return (PlannedSizeStatus.Undecided, null, atLargest);
            }

            if (power < target)
            {
                return (PlannedSizeStatus.LargestSizeTooSmall, null, atLargest);
            }
        }

        if (settled is null)
        {
            return (PlannedSizeStatus.Undecided, null, atLargest);
        }

        // The bound can be so close that rounding puts the power at the settled size just below the target.
        var size = Math.Min(settled.Value, largestSize);
        var probability = GetPowerUnchecked(size, first, second);
        while (probability < target)
        {
            size++;
            probability = GetPowerUnchecked(size, first, second);
        }

        while (size > 1)
        {
            if (!TryGetPower(size - 1, out var power))
            {
                return (PlannedSizeStatus.Undecided, null, atLargest);
            }

            if (power < target)
            {
                break;
            }

            (size, probability) = (size - 1, power);
        }

        return (PlannedSizeStatus.Found, size, probability);

        bool TryGetPower(int next, out double power)
        {
            stepsLeft -= Counts.GetLength(next, first) + Counts.GetLength(next, second);
            power = stepsLeft < 0L ? double.NaN : GetPowerUnchecked(next, first, second);
            return stepsLeft >= 0L;
        }
    }

    /// <summary>
    /// Finds a size from which the bound settles every larger study, or null if it settles none that an integer can count.
    /// </summary>
    private int? FindSettledSize(double target, double first, double second)
    {
        var (low, high) = (0L, 1L);
        while (!IsSettled(high, target, first, second))
        {
            if (high == int.MaxValue)
            {
                return null;
            }

            (low, high) = (high, Math.Min(2L * high, int.MaxValue));
        }

        while (high - low > 1L)
        {
            var middle = low + ((high - low) / 2L);
            if (IsSettled(middle, target, first, second))
            {
                high = middle;
            }
            else
            {
                low = middle;
            }
        }

        return (int)high;
    }

    /// <summary>Gets whether a bound shows that this study and every larger one reach the target.</summary>
    /// <remarks>
    /// <para>
    /// Take the first proportion as the smaller one, and write x and y for the two estimates. The study misses the difference
    /// if y - x is below u s(x, y), where s is the standard error times the square root of the size, and u is the critical
    /// value over that root. The function s is concave, so its tangent plane at the true proportions lies above it. Every miss
    /// is therefore also a low value of a weighted sum of independent terms, one for each pair of people. A larger study has a
    /// smaller u, so the same holds for it with the same weights.
    /// </para>
    /// <para>
    /// If the mean of the sum is above the values that miss, <see cref="PairedSum.GetTailBound"/> bounds the chance of so low
    /// a sum, and the bound falls as the study grows.
    /// </para>
    /// <para>
    /// The mean of the sum is not above those values until the power is about a half. For a lower target, the inequality of
    /// Berry and Esseen gives a lower limit for the power in both directions. The wrong direction has the same weights with
    /// the sign of u changed. A larger study has a u closer to zero, so the limit uses the least variance and the greatest
    /// third moment between -u and u. It then rises with the size.
    /// </para>
    /// </remarks>
    private bool IsSettled(double size, double target, double first, double second)
    {
        var (a, b) = (Math.Min(first, second), Math.Max(first, second));
        var (varianceA, varianceB) = (a * (1.0 - a), b * (1.0 - b));
        var root = Math.Sqrt(size);
        var u = _critical / root;

        // The standard error times the root, and its slopes along both proportions.
        double scale, slopeA, slopeB;
        if (IsPooled)
        {
            var mean = 0.5 * (a + b);
            scale = Math.Sqrt(2.0 * mean * (1.0 - mean));
            slopeA = slopeB = (1.0 - (2.0 * mean)) / (2.0 * scale);
        }
        else
        {
            scale = Math.Sqrt(varianceA + varianceB);
            slopeA = (1.0 - (2.0 * a)) / (2.0 * scale);
            slopeB = (1.0 - (2.0 * b)) / (2.0 * scale);
        }

        // Estimates of exactly 0 and 1 leave no standard error if the test is not pooled, and it then gives no result. The
        // logarithms keep the digits of a proportion close to 0 or 1.
        var corner = IsPooled ? 0.0 : Math.Exp(size * (GammaFunctions.LogOnePlus(-a) + Math.Log(b)));

        // How far the mean of the sum lies above the values that miss.
        var margin = b - a - (u * scale);
        if (margin > 0.0)
        {
            return GetSum(u).GetTailBound(size, margin) + corner <= 1.0 - target;
        }

        // The variance is a quadratic function of u, and the third moment is a convex one, so it is greatest at an end.
        var curvature = (slopeA * slopeA * varianceA) + (slopeB * slopeB * varianceB);
        var lowest = curvature > 0.0 ? ((slopeB * varianceB) - (slopeA * varianceA)) / curvature : 0.0;
        var leastVariance = GetSum(Math.Clamp(lowest, -u, u)).Variance;
        if (!(leastVariance > 0.0))
        {
            return false;
        }

        var deviation = Math.Sqrt(leastVariance);
        var error = PairedSum.GetNormalError(
            size, Math.Max(GetSum(-u).ThirdMoment, GetSum(u).ThirdMoment), leastVariance);
        var found = NormalDistribution.Standard.UpperProbability(-margin * root / deviation)
            + NormalDistribution.Standard.UpperProbability((b - a + (u * scale)) * root / deviation);
        return Math.Min(found, 0.5) - (2.0 * (error + corner)) >= target;

        PairedSum GetSum(double value) => new(a, b, 1.0 + (value * slopeA), 1.0 - (value * slopeB));
    }

    private double GetPowerUnchecked(int size, double first, double second)
    {
        return Evaluate(size, first, second, includeTails: false).Power;
    }

    /// <summary>
    /// Gets the power and, when requested, the significant results in each direction. Both use the same count probabilities.
    /// </summary>
    private (double Power, Tail Above, Tail Below) Evaluate(int size, double first, double second, bool includeTails)
    {
        using var firstCounts = new Counts(size, first);
        using var secondCounts = new Counts(size, second);
        var missed = 1.0;
        if (IsUsuallyFound(size, first, second))
        {
            // Close to one, the chance of a miss has digits that a sum of the other results would lose.
            missed = first <= second
                ? GetMissed(size, firstCounts, secondCounts)
                : GetMissed(size, secondCounts, firstCounts);
            if (!includeTails && missed <= 0.5)
            {
                return (1.0 - missed, default, default);
            }
        }

        var above = GetTail(size, secondCounts, firstCounts);
        var below = GetTail(size, firstCounts, secondCounts);
        var power = missed <= 0.5 ? 1.0 - missed : Math.Min(above.Probability + below.Probability, 1.0);
        return (power, above, below);
    }

    /// <summary>Gets whether the statistic would be significant if the estimates were the true proportions.</summary>
    private bool IsUsuallyFound(int size, double first, double second)
    {
        var mean = 0.5 * (first + second);
        var variance = IsPooled
            ? 2.0 * mean * (1.0 - mean)
            : (first * (1.0 - first)) + (second * (1.0 - second));
        return size * (first - second) * (first - second) >= _critical * _critical * variance;
    }

    /// <summary>Gets the chance that one count is significantly above the other.</summary>
    private Tail GetTail(int size, in Counts lower, in Counts higher)
    {
        // Raising the higher count or reducing the lower one raises the statistic. As the lower count falls, more of the
        // higher ones are significant, so one pass over each is enough.
        var (sum, moment, probability, excess) = (0.0, 0.0, 0.0, 0.0);
        var center = higher.Mode;
        var count = higher.Last;

        // Keep the full count apart, because it has no result with a lower count of zero if the test is not pooled. A
        // subtraction would lose the rest where that pair has nearly all of the probability.
        var (fullSum, fullMoment) = (0.0, 0.0);
        for (var other = lower.Last; other >= lower.First; other--)
        {
            while (count >= higher.First && IsSignificant(size, other, count))
            {
                var weight = higher[count];
                var weighted = weight * ((double)count - center);
                if (count == size)
                {
                    (fullSum, fullMoment) = (weight, weighted);
                }
                else
                {
                    sum += weight;
                    moment += weighted;
                }

                count--;
            }

            var hasFull = IsPooled || other > 0;
            var rowSum = hasFull ? sum + fullSum : sum;
            var rowMoment = hasFull ? moment + fullMoment : moment;
            probability += lower[other] * rowSum;
            excess += lower[other] * (rowMoment - (((double)other - center) * rowSum));
        }

        return new Tail(probability, excess);
    }

    /// <summary>Gets the chance that the test is not significant, where the second proportion is not the smaller one.</summary>
    private double GetMissed(int size, in Counts first, in Counts second)
    {
        // For each first count, the second counts between two limits miss. Neither limit falls as the first count rises.
        // Both sums start from the end that is unlikely when the test misses, so that neither is close to one there.
        var (belowUpper, upToLower, missed) = (0.0, 0.0, 0.0);
        // Each index can reach one past the study size, even if the size is int.MaxValue.
        var (upper, lower) = ((long)second.First, (long)second.First);
        for (var index = (long)first.First; index <= first.Last; index++)
        {
            var other = (int)index;
            while (upper <= second.Last && !IsSignificant(size, other, (int)upper))
            {
                belowUpper += second[(int)upper];
                upper++;
            }

            while (lower <= second.Last && IsSignificant(size, (int)lower, other))
            {
                upToLower += second[(int)lower];
                lower++;
            }

            missed += first[other] * Math.Max(belowUpper - upToLower, 0.0);
        }

        if (!IsPooled)
        {
            // Proportions of 0 and 1 leave no standard error. The test gives NaN, which is not significant.
            missed += GetProbability(first, 0) * GetProbability(second, size);
            missed += GetProbability(first, size) * GetProbability(second, 0);
        }

        return missed;

        static double GetProbability(in Counts counts, int count) =>
            count >= counts.First && count <= counts.Last ? counts[count] : 0.0;
    }

    /// <summary>Gets whether the test is significant with the second count above the first.</summary>
    /// <remarks>This ignores that a test that is not pooled has no result for counts of zero and the size.</remarks>
    private bool IsSignificant(int size, int lower, int higher)
    {
        // Far more than the rounding error of either side, and far less than the step from one count to the next.
        const double Close = 1e-9;

        if (higher <= lower)
        {
            return false;
        }

        // This compares the square of the statistic with that of the critical value, without a division or a root.
        var (n, x, y) = ((double)size, (double)lower, (double)higher);
        var square = _critical * _critical;
        var (statistic, limit) = IsPooled
            ? ((y - x) * (y - x) * 2.0 * n, square * (x + y) * (n - x + (n - y)))
            : ((y - x) * (y - x) * n, square * ((x * (n - x)) + (y * (n - y))));
        if (Math.Abs(statistic - limit) > Close * limit)
        {
            return statistic > limit;
        }

        // Too close to call, so ask the test itself. A p-value at the level is significant.
        return ProportionDifference.Compare(higher, size - higher, lower, size - lower, IsPooled).PValue <= Level;
    }

    // Excess is the mean difference in counts among significant pairs in this direction, times their probability.
    private readonly record struct Tail(double Probability, double Excess);

    /// <summary>The probabilities of the counts in one group, apart from those too small to matter.</summary>
    private readonly struct Counts : IDisposable
    {
        private readonly double[] _probabilities;

        public Counts(int size, double proportion)
        {
            (First, Last) = GetRange(size, proportion);
            Mode = (int)Math.Min(size, Math.Floor((size + 1.0) * proportion));
            _probabilities = ArrayPool<double>.Shared.Rent(Last - First + 1);

            var odds = proportion / (1.0 - proportion);
            var peak = new BinomialDistribution(size, proportion).Probability(Mode);
            _probabilities[Mode - First] = peak;

            var value = peak;
            for (var count = Mode; count < Last; count++)
            {
                value *= ((double)size - count) / (count + 1.0) * odds;
                _probabilities[count + 1 - First] = value;
            }

            value = peak;
            for (var count = Mode; count > First; count--)
            {
                value *= count / (size - count + 1.0) / odds;
                _probabilities[count - 1 - First] = value;
            }
        }

        public int First { get; }

        public int Last { get; }

        /// <summary>Gets the most likely count.</summary>
        public int Mode { get; }

        public double this[int count] => _probabilities[count - First];

        public void Dispose()
        {
            ArrayPool<double>.Shared.Return(_probabilities);
        }

        /// <summary>Gets how many counts are kept.</summary>
        public static long GetLength(int size, double proportion)
        {
            var (first, last) = GetRange(size, proportion);
            return (long)last - first + 1L;
        }

        private static (int First, int Last) GetRange(int size, double proportion)
        {
            // By Bernstein's inequality, a count outside these limits has a probability below 1e-60.
            const double Exponent = 138.2;
            var mean = size * proportion;
            var variance = mean * (1.0 - proportion);
            var reach = (Exponent / 3.0) + Math.Sqrt((Exponent * Exponent / 9.0) + (2.0 * Exponent * variance));
            return ((int)Math.Max(0.0, Math.Floor(mean - reach)), (int)Math.Min(size, Math.Ceiling(mean + reach)));
        }
    }
}
