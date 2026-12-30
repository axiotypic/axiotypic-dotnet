// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

public sealed class BinomialTestTests
{
    private static readonly ExactTail[] s_tails =
        [ExactTail.Lower, ExactTail.Upper, ExactTail.Doubled, ExactTail.ProbabilityOrder];

    [Fact]
    public void ThreeOfFourAtAQuarterMatchesTheHandCalculation()
    {
        // The probabilities of zero to four successes are 81, 108, 54, 12 and 1 over 256.
        var test = BinomialTest.Exact(3, 4, 0.25, ExactTail.ProbabilityOrder);
        Assert.Equal(13.0 / 256, test.PValue);
        Assert.Equal(0.75, test.Proportion);
        Assert.Equal((3, 4, 0.25), (test.Successes, test.Trials, test.NullProbability));
        Assert.Equal(ExactTail.ProbabilityOrder, test.Tail);
        Assert.Equal(13.0 / 256, BinomialTest.Exact(3, 4, 0.25, ExactTail.Upper).PValue);
        Assert.Equal(26.0 / 256, BinomialTest.Exact(3, 4, 0.25, ExactTail.Doubled).PValue);
        Assert.Equal(255.0 / 256, BinomialTest.Exact(3, 4, 0.25, ExactTail.Lower).PValue);
    }

    [Fact]
    public void SmallCasesMatchAListOfAllCounts()
    {
        // Whole-number weights settle every tie, also for a probability that a double cannot hold.
        var tied = 0;

        foreach (var (numerator, denominator) in new[] { (1, 2), (1, 3), (2, 3), (1, 4), (1, 5), (3, 10), (9, 10), (1, 7) })
        {
            var probability = (double)numerator / denominator;

            for (var trials = 1; trials <= 14; trials++)
            {
                var weights = Weigh(trials, numerator, denominator);
                var all = (double)BigInteger.Pow(denominator, trials);

                for (var k = 0; k <= trials; k++)
                {
                    var lower = Sum(weights[..(k + 1)]);
                    var upper = Sum(weights[k..]);
                    var ordered = Sum(weights.Where(w => w <= weights[k]));
                    double[] expected =
                    [
                        (double)lower / all, (double)upper / all,
                        Math.Min(1.0, 2.0 * (double)BigInteger.Min(lower, upper) / all), (double)ordered / all,
                    ];
                    tied += weights.Count(w => w == weights[k]) - 1;

                    foreach (var (tail, value) in s_tails.Zip(expected))
                    {
                        AssertClose(value, BinomialTest.Exact(k, trials, probability, tail), 1);
                    }
                }
            }
        }

        Assert.True(tied > 100, $"Only {tied} ties were checked.");
    }

    [Theory]
    [InlineData(0, 625)]
    [InlineData(1, 625)]
    [InlineData(2, 113)]
    public void ATieSurvivesTheRoundingOfAFifth(int successes, int ways)
    {
        // The probabilities are 256, 256, 96, 16 and 1 over 625. The double nearest to 1/5 is slightly larger, which
        // makes no success less likely than one.
        var test = BinomialTest.Exact(successes, 4, 1.0 / 5, ExactTail.ProbabilityOrder);
        AssertClose(ways / 625.0, test, 1);
    }

    [Fact]
    public void ATieAllowsARelativeDifferenceOfOneInTenMillion()
    {
        // With 2m fair trials, m successes are 1 + 1/m times as likely as m - 1.
        Assert.Equal(1.0, BinomialTest.Exact(19_999_999, 40_000_000, 0.5, ExactTail.ProbabilityOrder).PValue);

        var middle = new BinomialDistribution(10_000_000, 0.5).Probability(5_000_000);
        var test = BinomialTest.Exact(4_999_999, 10_000_000, 0.5, ExactTail.ProbabilityOrder);
        Assert.InRange(middle, 2e-4, 3e-4);
        Assert.Equal(1.0 - middle, test.PValue, 1e-12);
    }

    [Fact]
    public void ACountExactlyAtTheTieCutoffIsIncluded()
    {
        // The mode is (10000001 / 6000000) × (3 / 5) = 1 + 10⁻⁷ times as likely as the observed count.
        Assert.Equal(1.0, OrderedPValue(10_000_001, 0.625));
        Assert.Equal(1.0, OrderedPValue(5_999_999, 0.375));

        // Moving the probability by the last digit of a double puts the mode just past the cutoff.
        var middle = new BinomialDistribution(16_000_000, 0.625).Probability(10_000_000);
        Assert.InRange(middle, 2e-4, 3e-4);
        Assert.Equal(1.0 - middle, OrderedPValue(10_000_001, Math.BitDecrement(0.625)), 1e-12);
        Assert.Equal(1.0 - middle, OrderedPValue(5_999_999, Math.BitIncrement(0.375)), 1e-12);

        static double OrderedPValue(int successes, double probability) =>
            BinomialTest.Exact(successes, 16_000_000, probability, ExactTail.ProbabilityOrder).PValue;
    }

    [Fact]
    public void CountsOneRoundingFromTheTieCutoffMatchTheReferences()
    {
        // Each pair of cases has neighboring probabilities. Another count is a tie for the first and not for the second.
        var cases = ReferenceFile.Load("exact_tests.json").GetProperty("cutoff").EnumerateArray().ToArray();
        Assert.Equal(10, cases.Length);

        foreach (var reference in cases)
        {
            var test = BinomialTest.Exact(
                reference.GetProperty("observed").GetInt32(), reference.GetProperty("trials").GetInt32(),
                reference.GetProperty("nullProbability").GetDouble(), ExactTail.ProbabilityOrder);
            AssertClose(reference.GetProperty("probabilityOrder").GetDouble(), test, 1);
        }
    }

    [Theory]
    [InlineData(0.0, 0, 1.0, 1.0, 1.0)]
    [InlineData(0.0, 1, 1.0, 0.0, 0.0)]
    [InlineData(0.0, 4, 1.0, 0.0, 0.0)]
    [InlineData(1.0, 0, 0.0, 1.0, 0.0)]
    [InlineData(1.0, 3, 0.0, 1.0, 0.0)]
    [InlineData(1.0, 4, 1.0, 1.0, 1.0)]
    public void ACertainOutcomeLeavesOnePossibleCount(
        double probability, int successes, double lower, double upper, double twoSided)
    {
        double[] expected = [lower, upper, twoSided, twoSided];
        Assert.Equal(expected, s_tails.Select(t => BinomialTest.Exact(successes, 4, probability, t).PValue));
    }

    [Fact]
    public void ASmallUpperTailIsNotLostNextToOne()
    {
        // All 100 trials succeed, each with probability 2⁻⁸.
        var test = BinomialTest.Exact(100, 100, 1.0 / 256, ExactTail.Upper);
        Assert.Equal(0.0, 1.0 - new BinomialDistribution(100, 1.0 / 256).CumulativeProbability(99));
        AssertClose(Math.ScaleB(1.0, -800), test, 1);
    }

    [Theory]
    [InlineData(ExactTail.Doubled)]
    [InlineData(ExactTail.ProbabilityOrder)]
    public void TwoTailsThatAreEachTooSmallForADoubleStillAddUp(ExactTail tail)
    {
        // Each tail is 2⁻¹⁰⁷⁵, half of the smallest double.
        Assert.Equal(0.0, BinomialTest.Exact(1075, 1075, 0.5, ExactTail.Upper).PValue);
        Assert.Equal(double.Epsilon, BinomialTest.Exact(1075, 1075, 0.5, tail).PValue);
    }

    [Theory]
    [InlineData(1076, 2049, ExactTail.Doubled)]
    [InlineData(1076, 2049, ExactTail.ProbabilityOrder)]
    [InlineData(0, 2047, ExactTail.Doubled)]
    [InlineData(0, 2047, ExactTail.ProbabilityOrder)]
    public void UnequalTailsThatAreEachTooSmallForADoubleStillAddUp(int successes, int parts, ExactTail tail)
    {
        // The probabilities of the two ends are 0.423 and 0.148 times the smallest double.
        Assert.Equal(double.Epsilon, BinomialTest.Exact(successes, 1076, parts / 4096.0, tail).PValue);
    }

    [Fact]
    public void EveryReferenceMatches()
    {
        var cases = ReferenceFile.Load("exact_tests.json").GetProperty("binomial").EnumerateArray().ToArray();
        Assert.Equal(21, cases.Length);
        Assert.Contains(cases, c => c.GetProperty("tied").GetInt32() == 2);

        foreach (var reference in cases)
        {
            var successes = reference.GetProperty("observed").GetInt32();
            var trials = reference.GetProperty("trials").GetInt32();
            var probability = reference.GetProperty("nullProbability").GetDouble();

            foreach (var (tail, name) in s_tails.Zip(["lower", "upper", "doubled", "probabilityOrder"]))
            {
                AssertClose(Value(reference, name), BinomialTest.Exact(successes, trials, probability, tail), 1);
            }
        }

        static double Value(JsonElement reference, string name) => reference.GetProperty(name).GetDouble();
    }

    [Fact]
    public void ExchangingSuccessAndFailureExchangesOnlyTheTwoOneSidedTests()
    {
        // Subtracting each of these probabilities from one is exact, and every tail here is a normal double.
        foreach (var probability in new[] { 0.5, 0.25, 0.375, 1.0 / 1024 })
        {
            foreach (var trials in new[] { 1, 2, 7, 40, 101 })
            {
                for (var k = 0; k <= trials; k++)
                {
                    foreach (var (tail, reversed) in s_tails.Zip(
                        [ExactTail.Upper, ExactTail.Lower, ExactTail.Doubled, ExactTail.ProbabilityOrder]))
                    {
                        var expected = BinomialTest.Exact(k, trials, probability, tail).PValue;
                        AssertClose(expected, BinomialTest.Exact(trials - k, trials, 1.0 - probability, reversed), 2);
                    }
                }
            }
        }
    }

    [Fact]
    public void TheLargestNumberOfTrialsWorks()
    {
        const int Most = int.MaxValue;
        Assert.Equal(1.0, BinomialTest.Exact(Most, Most, 1.0, ExactTail.ProbabilityOrder).PValue);
        Assert.Equal(0.0, BinomialTest.Exact(Most, Most, 0.5, ExactTail.ProbabilityOrder).PValue);
        Assert.Equal(1.0, BinomialTest.Exact(Most, Most, 0.5, ExactTail.Lower).PValue);

        // The count is close to a Poisson count with a mean of 1, for which 0 to 3 have probability 8/3e.
        var poisson = 1.0 - (8.0 / (3.0 * Math.E));
        Assert.Equal(poisson, BinomialTest.Exact(4, Most, 1.0 / Most, ExactTail.ProbabilityOrder).PValue, 1e-8);
    }

    [Fact]
    public void InputThatTheTestCannotTakeIsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>("trials", () => BinomialTest.Exact(0, 0, 0.5, ExactTail.Upper));
        Assert.Throws<ArgumentOutOfRangeException>("trials", () => BinomialTest.Exact(0, -1, 0.5, ExactTail.Upper));
        Assert.Throws<ArgumentOutOfRangeException>("successes", () => BinomialTest.Exact(-1, 4, 0.5, ExactTail.Upper));
        Assert.Throws<ArgumentOutOfRangeException>("successes", () => BinomialTest.Exact(5, 4, 0.5, ExactTail.Upper));
        Assert.Throws<ArgumentOutOfRangeException>("tail", () => BinomialTest.Exact(1, 4, 0.5, (ExactTail)4));
        Assert.Throws<ArgumentOutOfRangeException>("tail", () => BinomialTest.Exact(1, 4, 0.5, (ExactTail)(-1)));

        foreach (var probability in new[]
        {
            -double.Epsilon, Math.BitIncrement(1.0), double.NaN, double.PositiveInfinity, double.NegativeInfinity,
        })
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                "nullProbability", () => BinomialTest.Exact(1, 4, probability, ExactTail.Upper));
        }
    }

    private static BigInteger[] Weigh(int trials, int numerator, int denominator)
    {
        var ways = BigInteger.One;
        var weights = new BigInteger[trials + 1];

        for (var k = 0; k <= trials; k++)
        {
            weights[k] = ways * BigInteger.Pow(numerator, k) * BigInteger.Pow(denominator - numerator, trials - k);
            ways = ways * (trials - k) / (k + 1);
        }

        return weights;
    }

    private static BigInteger Sum(IEnumerable<BigInteger> values) => values.Aggregate(BigInteger.Zero, (a, b) => a + b);

    private static void AssertClose(double expected, BinomialTestResult result, int calculations)
    {
        Assert.True(expected > 0.0);
        var steps = CountRoundings.Binomial(result.Trials, result.NullProbability, result.Successes);
        var allowed = CountRoundings.Allowed(expected, calculations * steps);
        Assert.True(
            Math.Abs(result.PValue - expected) <= allowed,
            FormattableString.Invariant($"Expected {expected:R}, got {result}, and {allowed:R} is allowed."));
    }
}
