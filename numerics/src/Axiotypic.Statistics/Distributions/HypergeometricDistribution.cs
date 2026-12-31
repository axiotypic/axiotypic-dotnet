// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// The distribution of the number of successes in draws without replacement from a finite population.
/// </summary>
/// <remarks>
/// <para>
/// Suppose K of N items are successes and you draw n items, each set of n being equally likely. The expected number of
/// successes is nK / N. The same distribution gives a cell of a table of two rows and two columns when its row and
/// column totals are fixed and the rows are independent of the columns.
/// </para>
/// <para>
/// Exchanging the successes and the draws gives the same distribution. The cost of a tail and of a sample grows with
/// the standard deviation, which is at most about 11,600.
/// </para>
/// <para>
/// For the probability of a count, see the notes on
/// <see href="https://docs.scipy.org/doc/scipy/reference/generated/scipy.stats.hypergeom.html">hypergeom in SciPy</see>.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using Axiotypic.Statistics.Distributions;
///
/// // Draw 5 of 13 items, of which 10 are successes.
/// var successes = new HypergeometricDistribution(population: 13, successes: 10, draws: 5);
/// var (fewest, most) = successes.Support;         // 2 and 5
/// double three = successes.Probability(3);        // 80/286
/// double fourOrMore = successes.UpperProbability(3); // 196/286
/// </code>
/// </example>
public sealed class HypergeometricDistribution : DiscreteDistribution
{
    // Each ratio of neighboring probabilities rounds a few times. Take a new probability from the formula after this
    // many, so that the errors of a long sum cannot build up.
    private const int RatiosPerProbability = 1024;

    // Two probabilities whose logarithms differ by more than this, relative to one plus their sizes, are in the right
    // order. It is over 200 times the error that the reference tests allow in a logarithm.
    private const double DistinctLogarithms = 1.0 / (1L << 40);

    private readonly int _smallest;
    private readonly int _largest;
    private readonly int _mode;

    // The number of equally likely sets of draws with each count or fewer, if these fit in 128 bits.
    private readonly UInt128[]? _ways;

    // The parts of the formula for a probability that depend only on the totals.
    private readonly double _squaredFactor;
    private readonly double _totalsError;

    /// <summary>Initializes a hypergeometric distribution.</summary>
    /// <param name="population">The number of items, which can be zero.</param>
    /// <param name="successes">The number of items in the population that are successes.</param>
    /// <param name="draws">The number of different items drawn.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A number is negative, or there are more successes or draws than items.
    /// </exception>
    public HypergeometricDistribution(int population, int successes, int draws)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(population);
        ArgumentOutOfRangeException.ThrowIfNegative(successes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(successes, population);
        ArgumentOutOfRangeException.ThrowIfNegative(draws);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(draws, population);
        Population = population;
        Successes = successes;
        Draws = draws;
        _smallest = (int)Math.Max(0L, (long)successes + draws - population);
        _largest = Math.Min(successes, draws);
        _mode = (int)((successes + 1L) * (draws + 1L) / (population + 2L));
        _ways = CountWays();

        if (_ways is null)
        {
            // With this many ways every total is positive.
            double failures = population - successes;
            double rest = population - draws;
            _squaredFactor = Math.Pow(2.0 * Math.PI, 3.0) * successes * failures * draws * rest / population;
            _totalsError = GammaFunctions.StirlingError(successes) + GammaFunctions.StirlingError(failures)
                + GammaFunctions.StirlingError(draws) + GammaFunctions.StirlingError(rest)
                - GammaFunctions.StirlingError(population);
        }
    }

    /// <summary>Gets the number of items in the population.</summary>
    public int Population { get; }

    /// <summary>Gets the number of items in the population that are successes.</summary>
    public int Successes { get; }

    /// <summary>Gets the number of items drawn.</summary>
    public int Draws { get; }

    /// <summary>Gets the smallest and the largest possible count. Every count between them is possible.</summary>
    /// <remarks>
    /// The smallest count can be more than 0. By convention, <see cref="DiscreteDistribution.Quantile"/> of 0 and
    /// <see cref="DiscreteDistribution.UpperQuantile"/> of 1 are still 0.
    /// </remarks>
    public (int Lower, int Upper) Support => (_smallest, _largest);

    /// <inheritdoc/>
    public override double Mean => Population == 0 ? 0.0 : (double)Successes * Draws / Population;

    /// <inheritdoc/>
    public override double Variance => Population <= 1
        ? 0.0
        : Mean * ((double)(Population - Successes) / Population) * ((Population - Draws) / (Population - 1.0));

    private protected override int? LargestCount => _largest;

    private protected override double Lean => Population <= 2
        ? 0.0
        : (Population - (2.0 * Successes)) / Population * ((Population - (2.0 * Draws)) / (Population - 2.0));

    // Counts the same distance from the two ends are equally likely if half of the population is drawn, or if half of
    // it are successes.
    private bool IsSymmetric => 2L * Successes == Population || 2L * Draws == Population;

    /// <summary>Draws one count.</summary>
    /// <remarks>
    /// A draw takes one uniform number, or none if only one count is possible. Rarely, rounding makes it take another.
    /// </remarks>
    /// <inheritdoc/>
    public override int Sample(IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);

        if (_smallest == _largest)
        {
            return _smallest;
        }

        var modeProbability = GetProbability(_mode);

        while (true)
        {
            // Give each count a part of the unit interval as long as its probability, from the mode outwards.
            var left = rng.NextDouble();
            var above = modeProbability;
            var below = _mode == _smallest ? 0.0 : modeProbability / GetRatio(_mode - 1);

            for (int high = _mode, low = _mode - 1; above > 0.0 || below > 0.0; high++, low--)
            {
                left -= above;
                if (left < 0.0)
                {
                    return high;
                }

                left -= below;
                if (left < 0.0)
                {
                    return low;
                }

                above = above > 0.0 && high < _largest ? above * GetRatio(high) : 0.0;
                below = below > 0.0 && low > _smallest ? below / GetRatio(low - 1) : 0.0;
            }
        }
    }

    private protected override double GetProbability(int k)
    {
        return k < _smallest ? 0.0
            : _ways is { } ways ? Divide(GetWays(ways, k), ways[^1])
            : GetScaledProbability(k, 1.0);
    }

    private protected override double GetLogProbability(int k)
    {
        if (k < _smallest)
        {
            return double.NegativeInfinity;
        }

        if (_ways is not null)
        {
            return Math.Log(GetProbability(k));
        }

        var (squaredFactor, exponent) = GetParts(k);
        return (0.5 * Math.Log(squaredFactor)) + exponent;
    }

    private protected override (double Lower, double Upper) GetScaledTails(int k)
    {
        if (k < _smallest)
        {
            return (0.0, TailScale);
        }

        if (_ways is { } ways)
        {
            var lowerWays = ways[k - _smallest];
            return (TailScale * Divide(lowerWays, ways[^1]), TailScale * Divide(ways[^1] - lowerWays, ways[^1]));
        }

        // Rounding could put a tail on the wrong side of a half, and that would move the median.
        if (IsSymmetric && (2L * k) + 1L == (long)_smallest + _largest)
        {
            return (0.5 * TailScale, 0.5 * TailScale);
        }

        // Add the probabilities away from the mode, where each is smaller than the one before.
        if (k < _mode)
        {
            var lower = SumTail(k, isUpper: false);
            return (lower, TailScale - lower);
        }

        var upper = SumTail(k + 1, isUpper: true);
        return (TailScale - upper, upper);
    }

    /// <summary>
    /// Gets the probability of all counts that are no more likely than a possible <paramref name="count"/>, which
    /// includes that count and every count exactly as likely.
    /// </summary>
    internal double GetProbabilityNoMoreLikely(int count)
    {
        if (_ways is { } ways)
        {
            var observed = GetWays(ways, count);
            var sum = UInt128.Zero;

            // The largest count can be the largest Int32, so step through the array and not the counts.
            for (var i = 0; i < ways.Length; i++)
            {
                var weight = GetWays(ways, _smallest + i);
                sum += weight <= observed ? weight : UInt128.Zero;
            }

            return Divide(sum, ways[^1]);
        }

        // The ratio of neighbors falls as the count grows, so the probabilities rise to the mode and then fall. At most
        // one ratio is 1. That makes the count below the mode as likely as the mode.
        if (count == _mode || (count == _mode - 1 && (Successes + 1L) * (Draws + 1L) % (Population + 2L) == 0))
        {
            return 1.0;
        }

        // Both tails are then zero. The comparison below could take long this far out.
        if (GetLogProbability(count) < -800.0)
        {
            return 0.0;
        }

        // Find the nearest count on the other side of the mode that is no more likely. It is one past the end if there
        // is none.
        var isAbove = count > _mode;
        var tooLikely = (long)_mode;
        var other = isAbove ? _smallest - 1L : _largest + 1L;

        if (IsSymmetric)
        {
            other = (long)_smallest + _largest - count;
        }
        else
        {
            while (Math.Abs(other - tooLikely) > 1)
            {
                var middle = (int)((other + tooLikely) / 2);
                if (CompareProbabilities(middle, count) > 0)
                {
                    tooLikely = middle;
                }
                else
                {
                    other = middle;
                }
            }
        }

        var tails = isAbove
            ? GetScaledTailsAt(count - 1).Upper + GetScaledTailsAt((int)other).Lower
            : GetScaledTailsAt(count).Lower + GetScaledTailsAt((int)(other - 1)).Upper;
        return Math.Min(TailScale, tails) / TailScale;
    }

    /// <summary>
    /// Compares the probabilities of two possible counts as integers, so that a tie is a tie and nothing else is.
    /// </summary>
    internal int CompareExactly(int first, int second)
    {
        if (first < second)
        {
            return -CompareExactly(second, first);
        }

        // Multiply the ratios of neighbors from the second count up to the first. Each of the four factors of a ratio
        // changes by one from a neighbor to the next, so each gives a run of whole numbers.
        var steps = first - second;
        var successesLeft = Successes - first + 1L;
        var failuresDrawn = Draws - first + 1L;
        var successesDrawn = second + 1L;
        var failuresLeft = (long)Population - Successes - Draws + second + 1L;

        // If about half of the population is drawn, or about half are successes, each run above the line nearly equals
        // one below it. Pair these, so that few numbers are left to multiply. The probabilities of two counts are often
        // very close there, which makes this comparison common.
        if (Math.Abs(successesLeft - successesDrawn) + Math.Abs(failuresDrawn - failuresLeft)
            > Math.Abs(successesLeft - failuresLeft) + Math.Abs(failuresDrawn - successesDrawn))
        {
            (successesDrawn, failuresLeft) = (failuresLeft, successesDrawn);
        }

        var (above, below) = MultiplyWithoutShared(successesLeft, successesDrawn, steps);
        var (moreAbove, moreBelow) = MultiplyWithoutShared(failuresDrawn, failuresLeft, steps);
        return (above * moreAbove).CompareTo(below * moreBelow);
    }

    /// <summary>
    /// Multiplies each of two runs of whole numbers with the same length, and leaves out the numbers that are in both.
    /// </summary>
    private static (BigInteger First, BigInteger Second) MultiplyWithoutShared(long first, long second, int count)
    {
        // Only the start of the lower run and the end of the higher one are not shared.
        var different = (int)Math.Min(Math.Abs(first - second), count);
        var skipped = count - different;
        return first < second
            ? (Multiply(first, different), Multiply(second + skipped, different))
            : (Multiply(first + skipped, different), Multiply(second, different));
    }

    /// <summary>Multiplies a run of whole numbers.</summary>
    /// <remarks>
    /// Halving keeps the two factors of each product about as long as each other, which makes large products faster.
    /// </remarks>
    internal static BigInteger Multiply(long first, int count)
    {
        if (count > 16)
        {
            var half = count / 2;
            return Multiply(first, half) * Multiply(first + half, count - half);
        }

        var product = BigInteger.One;
        for (var i = 0; i < count; i++)
        {
            product *= first + i;
        }

        return product;
    }

    /// <summary>
    /// Divides a number of ways by the total, which is under 2¹²⁷, and rounds once. A tail that a <see cref="double"/>
    /// can hold is then exact, so a quantile at it gives the right count.
    /// </summary>
    private static double Divide(UInt128 part, UInt128 whole)
    {
        if (part == UInt128.Zero || whole <= 1UL << 53)
        {
            // Both numbers are exact.
            return (double)part / (double)whole;
        }

        // Give the part as many bits as the total, and divide one bit at a time. The first or the second bit of the
        // quotient is then 1, so 56 bits hold at least two more than a double keeps.
        const int Bits = 56;
        var shift = (int)(UInt128.LeadingZeroCount(part) - UInt128.LeadingZeroCount(whole));
        var remainder = part << shift;
        var quotient = 0UL;

        for (var i = 0; i < Bits; i++)
        {
            quotient <<= 1;
            if (remainder >= whole)
            {
                remainder -= whole;
                quotient |= 1;
            }

            remainder <<= 1;
        }

        // A last bit of 1 says that something is left, so that the conversion does not take it for a tie.
        quotient |= remainder == UInt128.Zero ? 0UL : 1UL;
        return Math.ScaleB((double)quotient, 1 - Bits - shift);
    }

    private UInt128 GetWays(UInt128[] ways, int k)
    {
        var i = k - _smallest;
        return i == 0 ? ways[0] : ways[i] - ways[i - 1];
    }

    private int CompareProbabilities(int first, int second)
    {
        var a = GetLogProbability(first);
        var b = GetLogProbability(second);
        return Math.Abs(a - b) > DistinctLogarithms * (1.0 + Math.Abs(a) + Math.Abs(b))
            ? a.CompareTo(b)
            : CompareExactly(first, second);
    }

    /// <summary>
    /// Counts the sets of draws with each count or fewer. Returns null if the next multiplication could need more than
    /// 128 bits.
    /// </summary>
    private UInt128[]? CountWays()
    {
        // Successes and draws can change places. Take as draws the one with the smaller number of possible sets.
        var (marked, drawn) = Math.Min(Successes, Population - Successes) < Math.Min(Draws, Population - Draws)
            ? (Draws, Successes)
            : (Successes, Draws);
        var limit = UInt128.MaxValue / Math.Max(1UL, (ulong)marked * (ulong)drawn);

        if (Choose(Population, drawn, limit) is null)
        {
            return null;
        }

        // At the smallest count, either no success is drawn or every failure is.
        var weight = _smallest == 0
            ? Choose(Population - marked, drawn, limit)!.Value
            : Choose(marked, _smallest, limit)!.Value;
        var ways = new UInt128[_largest - _smallest + 1];
        ways[0] = weight;

        for (var i = 1; i < ways.Length; i++)
        {
            var (numerator, denominator) = GetRatioParts(_smallest + i - 1);
            weight = weight * numerator / denominator;
            ways[i] = ways[i - 1] + weight;
        }

        return ways;
    }

    /// <summary>Gets the number of ways to choose some of the items, or null if it is over the limit.</summary>
    private static UInt128? Choose(int items, int chosen, UInt128 limit)
    {
        chosen = Math.Min(chosen, items - chosen);
        var ways = UInt128.One;

        for (var i = 0; i < chosen; i++)
        {
            // The number of ways to choose more items, up to half, only grows. A product over 128 bits also means that
            // it is over the limit, which leaves room for a factor at least as large as the divisor.
            var factor = (ulong)(items - i);
            if (ways > UInt128.MaxValue / factor)
            {
                return null;
            }

            ways = ways * factor / (ulong)(i + 1);
            if (ways > limit)
            {
                return null;
            }
        }

        return ways;
    }

    /// <summary>Gets the probability of a possible count above <paramref name="k"/> by one, over that of k.</summary>
    private double GetRatio(int k)
    {
        var (numerator, denominator) = GetRatioParts(k);
        return (double)numerator / denominator;
    }

    private (ulong Numerator, ulong Denominator) GetRatioParts(int k)
    {
        var both = (long)Population - Successes - Draws + k;
        return ((ulong)(Successes - k) * (ulong)(Draws - k), (ulong)(k + 1L) * (ulong)(both + 1L));
    }

    /// <summary>Adds the probabilities of a count and of every count beyond it, times the scale of the tails.</summary>
    private double SumTail(int first, bool isUpper)
    {
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushka);
        var total = 0.0;
        var term = 0.0;
        var last = isUpper ? _largest : _smallest;

        for (var i = 0; ; i++)
        {
            var k = isUpper ? first + i : first - i;
            if (i % RatiosPerProbability == 0)
            {
                term = GetScaledProbability(k, TailScale);
            }

            sum.Add(term);
            total += term;
            if (k == last)
            {
                break;
            }

            // The ratios keep falling, so the terms that are left add up to less than a geometric series.
            var ratio = isUpper ? GetRatio(k) : 1.0 / GetRatio(k - 1);
            term *= ratio;
            if (term <= GammaFunctions.Negligible * total * (1.0 - ratio))
            {
                break;
            }
        }

        return sum.GetSum();
    }

    private double GetScaledProbability(int k, double scale)
    {
        var (squaredFactor, exponent) = GetParts(k);
        return GammaFunctions.ScaledExp(exponent, scale * Math.Sqrt(squaredFactor), 1.0);
    }

    /// <summary>
    /// Writes a probability as the square root of a factor times an exponential. Stirling's formula for each factorial
    /// leaves half the likelihood ratio statistic of the table in the exponent, as well as a small correction. That
    /// statistic is a sum of positive terms, so none cancels. Loader (2000) does this for the binomial distribution in
    /// Fast and accurate computation of binomial probabilities.
    /// </summary>
    private (double SquaredFactor, double Exponent) GetParts(int k)
    {
        long population = Population;
        long successesLeft = Successes - k;
        long failuresDrawn = Draws - k;
        var failuresLeft = population - Successes - failuresDrawn;

        // Every cell is this far from its expected count, up or down. The products are exact.
        var excess = (double)((k * failuresLeft) - (successesLeft * failuresDrawn)) / population;
        var squaredFactor = _squaredFactor;
        var exponent = _totalsError;
        AddCell(k, Successes, Draws, excess);
        AddCell(failuresLeft, population - Successes, population - Draws, excess);
        AddCell(successesLeft, Successes, population - Draws, -excess);
        AddCell(failuresDrawn, population - Successes, Draws, -excess);
        return (squaredFactor, exponent);

        void AddCell(long count, long row, long column, double difference)
        {
            var expected = (double)(row * column) / population;
            if (count == 0)
            {
                exponent -= expected;
                return;
            }

            squaredFactor /= 2.0 * Math.PI * count;
            exponent -= (count * GammaFunctions.Deviance(-difference / count, expected / count))
                + GammaFunctions.StirlingError(count);
        }
    }
}
