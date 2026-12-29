// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

public sealed class HypergeometricDistributionTests
{
    private static readonly double[] s_probabilities = [1e-200, 1e-9, 0.01, 0.4];

    [Fact]
    public void TheMomentsComeFromTheParameters()
    {
        // The mean is 5 × 10 / 13, and the variance is the mean times (3 / 13) (8 / 12).
        var distribution = new HypergeometricDistribution(population: 13, successes: 10, draws: 5);
        Assert.Equal(13, distribution.Population);
        Assert.Equal(10, distribution.Successes);
        Assert.Equal(5, distribution.Draws);
        Assert.Equal((2, 5), distribution.Support);
        Assert.Equal(50.0 / 13.0, distribution.Mean, 1e-15);
        Assert.Equal(100.0 / 169.0, distribution.Variance, 1e-15);
        Assert.Equal(10.0 / 13.0, distribution.StandardDeviation, 1e-15);
    }

    [Theory]
    [InlineData(-1, 0, 0, "population")]
    [InlineData(5, -1, 2, "successes")]
    [InlineData(5, 6, 2, "successes")]
    [InlineData(5, 2, -1, "draws")]
    [InlineData(5, 2, 6, "draws")]
    [InlineData(0, 1, 0, "successes")]
    [InlineData(int.MaxValue, 2, int.MinValue, "draws")]
    public void ImpossibleNumbersOfItemsAreRefused(int population, int successes, int draws, string name)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            name, () => new HypergeometricDistribution(population, successes, draws));
    }

    [Fact]
    public void EveryTinyPopulationMatchesAListOfAllDraws()
    {
        for (var population = 0; population <= 10; population++)
        {
            for (var successes = 0; successes <= population; successes++)
            {
                for (var draws = 0; draws <= population; draws++)
                {
                    // List the sets of draws. The first items are the successes.
                    var ways = new long[population + 1];
                    foreach (var set in Enumerable.Range(0, 1 << population))
                    {
                        if (BitOperations.PopCount((uint)set) == draws)
                        {
                            ways[BitOperations.PopCount((uint)set & ((1u << successes) - 1))]++;
                        }
                    }

                    AssertMatches(ways, new HypergeometricDistribution(population, successes, draws));
                }
            }
        }

        static void AssertMatches(long[] ways, HypergeometricDistribution distribution)
        {
            // These whole numbers are small, so each quotient is the double nearest to the fraction.
            var total = (double)ways.Sum();
            var possible = Enumerable.Range(0, ways.Length).Where(k => ways[k] > 0).ToArray();
            Assert.Equal((possible[0], possible[^1]), distribution.Support);
            var sum = 0L;

            for (var k = 0; k < ways.Length; k++)
            {
                sum += ways[k];
                Assert.Equal(ways[k] / total, distribution.Probability(k));
                Assert.Equal(sum / total, distribution.CumulativeProbability(k));
                Assert.Equal((total - sum) / total, distribution.UpperProbability(k));
                Assert.Equal(Math.Log(ways[k] / total), distribution.LogProbability(k), 1e-15);

                if (ways[k] > 0)
                {
                    Assert.Equal(k, distribution.Quantile(sum / total));
                    Assert.Equal(k, distribution.UpperQuantile((total - sum) / total));
                    Assert.Equal(
                        ways.Where(w => w <= ways[k]).Sum() / total, distribution.GetProbabilityNoMoreLikely(k));
                }
            }

            var mean = Enumerable.Range(0, ways.Length).Sum(k => k * ways[k]) / total;
            var variance = Enumerable.Range(0, ways.Length).Sum(k => Math.Pow(k - mean, 2) * ways[k]) / total;
            Assert.Equal(mean, distribution.Mean, 1e-14);
            Assert.Equal(variance, distribution.Variance, 1e-14);
        }
    }

    [Fact]
    public void ProbabilitiesMatchWholeNumbersOfWaysOnBothSidesOf128Bits()
    {
        // Up to about 119 items the library counts ways in 128 bits, and from there it uses a formula. The largest
        // integers here have about 400 bits.
        var rng = new Philox(1056);

        for (var i = 0; i < 300; i++)
        {
            var population = 60 + rng.NextInt32(340);
            var successes = rng.NextInt32(population + 1);
            var draws = rng.NextInt32(population + 1);
            var distribution = new HypergeometricDistribution(population, successes, draws);
            var (smallest, largest) = distribution.Support;
            var ways = Enumerable.Range(smallest, largest - smallest + 1)
                .Select(k => Choose(successes, k) * Choose(population - successes, draws - k)).ToArray();
            var total = Choose(population, draws);
            Assert.Equal(total, ways.Aggregate(BigInteger.Add));
            var sum = BigInteger.Zero;

            for (var k = smallest; k <= largest; k++)
            {
                var count = ways[k - smallest];
                sum += count;
                var what = $"{population} {successes} {draws} at {k}";
                var steps = CountRoundings.Hypergeometric(distribution, k);
                AssertFraction(count, total, distribution.Probability(k), steps, what);
                AssertFraction(sum, total, distribution.CumulativeProbability(k), steps, what);
                AssertFraction(total - sum, total, distribution.UpperProbability(k), steps, what);
                AssertFraction(
                    ways.Where(w => w <= count).Aggregate(BigInteger.Add), total,
                    distribution.GetProbabilityNoMoreLikely(k), steps, what);
            }
        }
    }

    [Fact]
    public void AComparisonOfIntegersFindsTiesAndTheOrderOfOtherCounts()
    {
        foreach (var (population, successes, draws) in new[]
            {
                (31, 11, 14), (15, 4, 4), (40, 25, 30), (24, 12, 9), (147, 49, 72), (159, 40, 52), (400, 150, 330),
                (102, 52, 52), (102, 50, 52), (101, 50, 51), (101, 40, 50), (120, 40, 61),
            })
        {
            var distribution = new HypergeometricDistribution(population, successes, draws);
            var (smallest, largest) = distribution.Support;
            var ways = Enumerable.Range(smallest, largest - smallest + 1)
                .Select(k => Choose(successes, k) * Choose(population - successes, draws - k)).ToArray();

            for (var first = smallest; first <= largest; first++)
            {
                for (var second = smallest; second <= largest; second++)
                {
                    Assert.Equal(
                        Math.Sign(ways[first - smallest].CompareTo(ways[second - smallest])),
                        Math.Sign(distribution.CompareExactly(first, second)));
                }
            }
        }
    }

    [Theory]
    [InlineData(2_000_000_000, 1_000_000_001, 1_000_000_001, 22_501)]
    [InlineData(2_000_000_000, 999_999_990, 1_000_000_007, 3_000)]
    [InlineData(int.MaxValue - 1, 1_073_741_824, 1_073_741_821, 3_000)]
    public void NearlyBalancedTotalsLeaveFewNumbersToCompare(int population, int successes, int draws, int distance)
    {
        // Both tails have nearly the same probabilities, so a p-value always compares these two as whole numbers. The
        // products of every ratio would need megabytes.
        var distribution = new HypergeometricDistribution(population, successes, draws);
        var above = (int)Math.Round(distribution.Mean) + distance;
        var mirror = (int)Math.Round((2.0 * distribution.Mean) - above);
        var first = distribution.CompareExactly(above, mirror);

        var before = AllocationCounter.Start();
        var again = distribution.CompareExactly(above, mirror);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 20_000);
        Assert.Equal(first, again);

        var (numerator, denominator) = (BigInteger.One, BigInteger.One);
        for (var k = mirror; k < above; k++)
        {
            numerator *= new BigInteger(successes - k) * (draws - k);
            denominator *= new BigInteger(k + 1L) * ((long)population - successes - draws + k + 1);

            // Keep the products short. What is left of each still says which is larger, unless they are very close.
            var extra = (int)long.Max(0, numerator.GetBitLength() - 4_000);
            numerator >>= extra;
            denominator >>= extra;
        }

        Assert.True(BigInteger.Abs(numerator - denominator) > numerator >> 3_000);
        Assert.Equal(numerator.CompareTo(denominator), Math.Sign(first));
    }

    [Theory]
    [InlineData(147, 49, 72, 19, 29)]
    [InlineData(159, 40, 52, 12, 14)]
    [InlineData(167, 48, 49, 13, 15)]
    public void ATieInALopsidedDistributionCountsBothSides(
        int population, int successes, int draws, int below, int above)
    {
        // These two counts are exactly as likely. The number of ways does not fit in 128 bits.
        Assert.Equal(
            Choose(successes, below) * Choose(population - successes, draws - below),
            Choose(successes, above) * Choose(population - successes, draws - above));
        var distribution = new HypergeometricDistribution(population, successes, draws);
        var tails = distribution.CumulativeProbability(below) + distribution.UpperProbability(above - 1);
        Assert.Equal(tails, distribution.GetProbabilityNoMoreLikely(below));
        Assert.Equal(tails, distribution.GetProbabilityNoMoreLikely(above), 1e-15);
    }

    [Fact]
    public void AProbabilityFromWholeNumbersIsTheNearestDouble()
    {
        foreach (var (population, successes, draws) in new[]
            {
                (13, 10, 5), (52, 13, 13), (90, 45, 45), (100, 50, 50), (112, 56, 56), (119, 40, 59), (1000, 3, 500),
                (int.MaxValue, 2, 1_000_000_000), (int.MaxValue, 1, 1), (1_429_694_576, 2, 554_189_026),
                (1_000_000_007, 3, 600_000_001),
            })
        {
            var distribution = new HypergeometricDistribution(population, successes, draws);
            var (smallest, largest) = distribution.Support;
            var drawn = Math.Min(successes, draws);
            var marked = Math.Max(successes, draws);
            var total = Choose(population, drawn);
            var sum = BigInteger.Zero;

            for (var k = smallest; k <= largest; k++)
            {
                var ways = Choose(marked, k) * Choose(population - marked, drawn - k);
                sum += ways;
                AssertNearest(ways, total, distribution.Probability(k));
                AssertNearest(sum, total, distribution.CumulativeProbability(k));
                AssertNearest(total - sum, total, distribution.UpperProbability(k));
            }
        }
    }

    [Fact]
    public void AQuantileAtATailThatADoubleHoldsIsItsCount()
    {
        // The probability of no success is exactly 3/8.
        var lower = new HypergeometricDistribution(1_429_694_576, 2, 554_189_026);
        Assert.Equal(0.375, lower.CumulativeProbability(0));
        Assert.Equal(0, lower.Quantile(0.375));
        Assert.Equal(1, lower.Quantile(Math.BitIncrement(0.375)));

        // The probability of any success is exactly 23/32.
        var upper = new HypergeometricDistribution(1_108_652_161, 2, 520_700_565);
        Assert.Equal(23.0 / 32, upper.UpperProbability(0));
        Assert.Equal(0, upper.UpperQuantile(23.0 / 32));
        Assert.Equal(1, upper.UpperQuantile(Math.BitDecrement(23.0 / 32)));
    }

    [Fact]
    public void ExchangingSuccessesAndDrawsChangesNothing()
    {
        foreach (var (population, successes, draws) in Cases())
        {
            var one = new HypergeometricDistribution(population, successes, draws);
            var other = new HypergeometricDistribution(population, draws, successes);
            Assert.Equal(one.Support, other.Support);

            foreach (var k in Counts(one))
            {
                var steps = CountRoundings.Hypergeometric(one, k);
                AssertClose(one.Probability(k), other.Probability(k), steps);
                AssertClose(one.CumulativeProbability(k), other.CumulativeProbability(k), steps);
                AssertClose(one.UpperProbability(k), other.UpperProbability(k), steps);
            }
        }
    }

    [Fact]
    public void ExchangingSuccessesAndFailuresExchangesTheTails()
    {
        foreach (var (population, successes, draws) in Cases())
        {
            var one = new HypergeometricDistribution(population, successes, draws);
            var other = new HypergeometricDistribution(population, population - successes, draws);
            Assert.Equal((draws - one.Support.Upper, draws - one.Support.Lower), other.Support);

            foreach (var k in Counts(one))
            {
                var steps = CountRoundings.Hypergeometric(one, k);
                AssertClose(one.Probability(k), other.Probability(draws - k), steps);
                AssertClose(one.CumulativeProbability(k), other.UpperProbability(draws - k - 1), steps);
                AssertClose(one.UpperProbability(k), other.CumulativeProbability(draws - k - 1), steps);
            }
        }
    }

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(1, 1, 1, 1)]
    [InlineData(7, 0, 4, 0)]
    [InlineData(7, 7, 4, 4)]
    [InlineData(7, 4, 0, 0)]
    [InlineData(7, 4, 7, 4)]
    [InlineData(int.MaxValue, 0, int.MaxValue, 0)]
    [InlineData(int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue)]
    [InlineData(int.MaxValue, int.MaxValue, 1_000_000_000, 1_000_000_000)]
    public void ACertainCountHasAllTheProbability(int population, int successes, int draws, int certain)
    {
        var distribution = new HypergeometricDistribution(population, successes, draws);
        Assert.Equal((certain, certain), distribution.Support);
        Assert.Equal(certain, distribution.Mean);
        Assert.Equal(0.0, distribution.Variance);
        Assert.Equal(1.0, distribution.Probability(certain));
        Assert.Equal(0.0, distribution.LogProbability(certain));
        Assert.Equal(1.0, distribution.GetProbabilityNoMoreLikely(certain));
        Assert.Equal(certain, distribution.Quantile(0.5));
        Assert.Equal(certain, distribution.UpperQuantile(0.5));
        Assert.Equal(certain, distribution.Quantile(1));

        foreach (var k in new[] { int.MinValue, -1, certain - 1, certain, int.MaxValue })
        {
            Assert.Equal(k >= certain ? 1.0 : 0.0, distribution.CumulativeProbability(k));
            Assert.Equal(k >= certain ? 0.0 : 1.0, distribution.UpperProbability(k));
        }

        // There is nothing to draw, so the source stays where it was.
        var rng = new Philox(3);
        Assert.Equal(certain, distribution.Sample(rng));
        Assert.Equal(new Philox(3).NextUInt64(), rng.NextUInt64());
    }

    [Theory]
    [InlineData(13, 10, 5)]
    [InlineData(1000, 997, 500)]
    [InlineData(12345, 6789, 9012)]
    [InlineData(int.MaxValue, 1_500_000_000, 1_000_000_000)]
    public void ACountOutsideTheSupportIsNotPossible(int population, int successes, int draws)
    {
        var distribution = new HypergeometricDistribution(population, successes, draws);
        var (smallest, largest) = distribution.Support;
        Assert.True(smallest > 0);

        foreach (var k in new[] { int.MinValue, -1, 0, smallest - 1, largest + 1, int.MaxValue })
        {
            Assert.Equal(0.0, distribution.Probability(k));
            Assert.Equal(double.NegativeInfinity, distribution.LogProbability(k));
            Assert.Equal(k < smallest ? 0.0 : 1.0, distribution.CumulativeProbability(k));
            Assert.Equal(k < smallest ? 1.0 : 0.0, distribution.UpperProbability(k));
        }

        Assert.True(double.IsFinite(distribution.LogProbability(smallest)));
        Assert.True(double.IsFinite(distribution.LogProbability(largest)));
        Assert.Equal(1.0, distribution.CumulativeProbability(largest));
        Assert.Equal(0, distribution.Quantile(0));
        Assert.Equal(largest, distribution.Quantile(1));
        Assert.True(distribution.Quantile(double.Epsilon) >= smallest);
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(202, 101)]
    [InlineData(1_000_002, 500_001)]
    [InlineData(int.MaxValue - 1, 1_073_741_823)]
    public void TheMedianOfAnEvenlySplitPopulationIsTheLowerOfTheTwoMiddleCounts(int population, int successes)
    {
        // An odd number of draws leaves an even number of counts, and each is as likely as the one opposite.
        var distribution = new HypergeometricDistribution(population, successes, successes);
        var middle = successes / 2;
        Assert.Equal(0.5, distribution.CumulativeProbability(middle));
        Assert.Equal(0.5, distribution.UpperProbability(middle));
        Assert.Equal(middle, distribution.Quantile(0.5));
        Assert.Equal(middle, distribution.UpperQuantile(0.5));
        Assert.Equal(1.0, distribution.GetProbabilityNoMoreLikely(middle));
        Assert.Equal(1.0, distribution.GetProbabilityNoMoreLikely(middle + 1));
    }

    [Fact]
    public void AProbabilityFarBelowTheSmallestDoubleRoundsToZero()
    {
        // All 500,000 draws are successes. The logarithm is minus that of C(1000000, 500000), about -693,140.
        var distribution = new HypergeometricDistribution(1_000_000, 500_000, 500_000);
        Assert.Equal(0.0, distribution.Probability(500_000));
        Assert.Equal(0.0, distribution.UpperProbability(499_999));
        Assert.Equal(0.0, distribution.GetProbabilityNoMoreLikely(500_000));
        Assert.InRange(distribution.LogProbability(500_000), -693_141, -693_139);
    }

    [Theory]
    [InlineData(13, 10, 5)]
    [InlineData(147, 49, 72)]
    [InlineData(1000, 400, 300)]
    public void EachCountGetsAPartOfTheUnitIntervalAsLongAsItsProbability(int population, int successes, int draws)
    {
        // Evenly spaced uniform numbers land in each part in proportion to its length, give or take one at each end.
        const int Points = 1 << 16;
        var distribution = new HypergeometricDistribution(population, successes, draws);
        var words = Enumerable.Range(0, Points).Select(i => ((ulong)i << 48) + (1UL << 47)).ToArray();
        var source = new ScriptedSource(words);
        var counts = distribution.Sample(Points, source).GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());

        for (var k = distribution.Support.Lower; k <= distribution.Support.Upper; k++)
        {
            Assert.InRange(counts.GetValueOrDefault(k) - (distribution.Probability(k) * Points), -1.0, 1.0);
        }

        Assert.Equal(Points, source.Used);
    }

    [Theory]
    [InlineData(10, 4, 3)]
    [InlineData(1_000_000, 300_000, 5_000)]
    [InlineData(int.MaxValue, 1_500_000_000, 1_000_000_000)]
    public void EveryOverloadDrawsTheSameCounts(int population, int successes, int draws)
    {
        var distribution = new HypergeometricDistribution(population, successes, draws);
        var source = new Philox(421);
        var expected = Enumerable.Range(0, 20).Select(_ => distribution.Sample(source)).ToArray();
        Assert.All(expected, k => Assert.InRange(k, distribution.Support.Lower, distribution.Support.Upper));
        Assert.Equal(distribution.Mean, expected.Average(), 5 * distribution.StandardDeviation / Math.Sqrt(20));

        Assert.Equal(expected, distribution.Sample(20, new Philox(421)));
        var values = new int[20];
        distribution.Sample(values.AsSpan(), new Philox(421));
        Assert.Equal(expected, values);
        var cells = new int[20];
        distribution.Sample(cells.AsTensorSpan([4, 5]), new Philox(421));
        Assert.Equal(expected, cells);
        Assert.Throws<ArgumentNullException>("rng", () => distribution.Sample(null!));
    }

    [Fact]
    public void TheReadmeExampleHasTheseResults()
    {
        // 13 of the 52 cards in a pack are hearts. The number of hands of five without one is C(39, 5) = 575,757.
        var hearts = new HypergeometricDistribution(population: 52, successes: 13, draws: 5);
        Assert.Equal((0, 5), hearts.Support);
        Assert.Equal(575_757.0 / 2_598_960.0, hearts.Probability(0));
        Assert.Equal(0.3670, hearts.UpperProbability(1), 5e-5);
        Assert.Equal(1.25, hearts.Mean);
    }

    private static IEnumerable<(int Population, int Successes, int Draws)> Cases() =>
    [
        (13, 10, 5), (119, 40, 59), (150, 60, 71), (1000, 997, 500), (12345, 678, 9012), (1_000_000, 500, 1000),
        (int.MaxValue, 1_500_000_000, 1_000_000_000),
    ];

    private static int[] Counts(HypergeometricDistribution distribution) =>
    [
        .. s_probabilities.SelectMany(p => new[] { distribution.Quantile(p), distribution.UpperQuantile(p) }),
    ];

    private static void AssertNearest(BigInteger part, BigInteger whole, double actual)
    {
        // Write the double as a whole number over a power of two, and compare its error with those of its neighbors.
        BigInteger Error(double value) =>
            BigInteger.Abs((new BigInteger(Math.ScaleB(value, 200)) * whole) - (part << 200));

        Assert.True(Error(actual) <= Error(Math.BitIncrement(actual)), $"{part}/{whole}: got {actual:R}.");
        Assert.True(Error(actual) <= Error(Math.BitDecrement(actual)), $"{part}/{whole}: got {actual:R}.");
    }

    private static BigInteger Choose(int items, int chosen)
    {
        var ways = BigInteger.One;
        for (var i = 0; i < chosen; i++)
        {
            ways = ways * (items - i) / (i + 1);
        }

        return ways;
    }

    private static void AssertClose(double expected, double actual, double steps)
    {
        // Both numbers are rounded.
        Assert.Equal(expected, actual, 2.0 * CountRoundings.Allowed(expected, steps));
    }

    private static void AssertFraction(BigInteger part, BigInteger whole, double actual, double steps, string what)
    {
        // Shift the fraction so that the quotient has over 100 bits, and none of its digits come from a double.
        var expected = Math.ScaleB((double)((part << 1000) / whole), -1000);
        var allowed = CountRoundings.Allowed(expected, steps);
        Assert.True(
            Math.Abs(actual - expected) <= allowed,
            FormattableString.Invariant($"{what}: expected {expected:R}, got {actual:R}, and {allowed:R} is allowed."));
    }
}
