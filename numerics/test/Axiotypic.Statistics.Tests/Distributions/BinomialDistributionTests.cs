// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

public sealed class BinomialDistributionTests
{
    [Fact]
    public void TheMomentsComeFromTheParameters()
    {
        var distribution = new BinomialDistribution(100, 0.2);
        Assert.Equal(100, distribution.Trials);
        Assert.Equal(0.2, distribution.SuccessProbability);
        Assert.Equal(20.0, distribution.Mean);
        Assert.Equal(16.0, distribution.Variance);
        Assert.Equal(4.0, distribution.StandardDeviation);
    }

    [Theory]
    [InlineData(-1, 0.5, "trials")]
    [InlineData(int.MinValue, 0.5, "trials")]
    [InlineData(5, -5e-324, "probability")]
    [InlineData(5, 1.0000000000000002, "probability")]
    [InlineData(5, double.NaN, "probability")]
    [InlineData(0, double.PositiveInfinity, "probability")]
    public void ParametersThatNextBinomialRefusesAreRefused(int trials, double probability, string name)
    {
        Assert.Throws<ArgumentOutOfRangeException>(name, () => new Philox(1).NextBinomial(trials, probability));
        var exception = Assert.Throws<ArgumentOutOfRangeException>(
            name, () => new BinomialDistribution(trials, probability));
        Assert.Equal(name == "trials" ? trials : (object)probability, exception.ActualValue);
    }

    [Fact]
    public void ProbabilitiesMatchACalculationByHand()
    {
        // With four trials and a probability of a quarter these are 81, 108, 54, 12 and 1 over 256.
        var distribution = new BinomialDistribution(4, 0.25);
        double[] weights = [81, 108, 54, 12, 1];
        var sum = 0.0;

        for (var k = 0; k < weights.Length; k++)
        {
            var expected = weights[k] / 256.0;
            sum += expected;
            Assert.Equal(expected, distribution.Probability(k), 1e-15);
            Assert.Equal(Math.Log(expected), distribution.LogProbability(k), 1e-14);
            Assert.Equal(sum, distribution.CumulativeProbability(k), 1e-15);
            Assert.Equal(1.0 - sum, distribution.UpperProbability(k), 1e-15);
        }
    }

    [Fact]
    public void TheReadmeExampleHasTheseResults()
    {
        // The first three are sums of exact fractions.
        var faults = new BinomialDistribution(trials: 100, probability: 0.05);
        Assert.Equal(0.028188294163416117, faults.UpperProbability(9), 1e-15);
        Assert.Equal(0.011472410067484706, faults.UpperProbability(10), 1e-15);
        Assert.Equal(0.016715884095931412, faults.Probability(10), 1e-15);
        Assert.Equal(11, faults.UpperQuantile(0.01));
    }

    [Theory]
    [InlineData(0, 0.0, 0)]
    [InlineData(0, 0.3, 0)]
    [InlineData(0, 1.0, 0)]
    [InlineData(7, 0.0, 0)]
    [InlineData(7, 1.0, 7)]
    [InlineData(1, 1.0, 1)]
    [InlineData(int.MaxValue, 0.0, 0)]
    [InlineData(int.MaxValue, 1.0, int.MaxValue)]
    public void ACertainCountHasAllTheProbability(int trials, double probability, int certain)
    {
        var distribution = new BinomialDistribution(trials, probability);
        Assert.Equal(0.0, distribution.StandardDeviation);
        Assert.Equal(1.0, distribution.Probability(certain));
        Assert.Equal(
            BitConverter.DoubleToInt64Bits(0.0), BitConverter.DoubleToInt64Bits(distribution.LogProbability(certain)));

        foreach (var k in new[] { int.MinValue, -1, 0, 1, 3, 6, 7, 8, int.MaxValue - 1, int.MaxValue })
        {
            if (k != certain)
            {
                Assert.Equal(0.0, distribution.Probability(k));
                Assert.Equal(double.NegativeInfinity, distribution.LogProbability(k));
            }

            // Compare the bits, because a negative zero equals zero.
            Assert.Equal(
                BitConverter.DoubleToInt64Bits(k >= certain ? 1.0 : 0.0),
                BitConverter.DoubleToInt64Bits(distribution.CumulativeProbability(k)));
            Assert.Equal(k >= certain ? 0.0 : 1.0, distribution.UpperProbability(k));
        }

        foreach (var p in new[] { double.Epsilon, 0.5, Math.BitDecrement(1.0) })
        {
            Assert.Equal(certain, distribution.Quantile(p));
            Assert.Equal(certain, distribution.UpperQuantile(p));
        }

        // Every count, from 0 up, has a cumulative probability of at least 0.
        Assert.Equal(0, distribution.Quantile(0));
        Assert.Equal(certain, distribution.Quantile(1));
        Assert.Equal(0, distribution.UpperQuantile(1));
        Assert.Equal(certain, distribution.UpperQuantile(0));
        Assert.Equal(Enumerable.Repeat(certain, 5), distribution.Sample(5, new Philox(3)));
    }

    [Fact]
    public void ANegativeZeroIsZero()
    {
        var distribution = new BinomialDistribution(7, -0.0);
        Assert.Equal(1.0, distribution.Probability(0));
        Assert.Equal(BitConverter.DoubleToInt64Bits(0.0), BitConverter.DoubleToInt64Bits(distribution.LogProbability(0)));
        Assert.Equal(0, distribution.Quantile(1));
    }

    [Theory]
    [InlineData(1, 0.3)]
    [InlineData(12, 0.5)]
    [InlineData(1_000_000, 1e-300)]
    [InlineData(1_000_000, 0.7)]
    public void ACountBelowZeroOrAboveTheTrialsIsNotPossible(int trials, double probability)
    {
        var distribution = new BinomialDistribution(trials, probability);

        foreach (var k in new[] { int.MinValue, -1, trials + 1, int.MaxValue })
        {
            Assert.Equal(0.0, distribution.Probability(k));
            Assert.Equal(double.NegativeInfinity, distribution.LogProbability(k));
            Assert.Equal(k < 0 ? 0.0 : 1.0, distribution.CumulativeProbability(k));
            Assert.Equal(k < 0 ? 1.0 : 0.0, distribution.UpperProbability(k));
        }

        Assert.Equal(1.0, distribution.CumulativeProbability(trials));
        Assert.Equal(0.0, distribution.UpperProbability(trials));
        Assert.True(double.IsFinite(distribution.LogProbability(trials)));
        Assert.Equal(0, distribution.Quantile(0));
        Assert.Equal(trials, distribution.Quantile(1));
        Assert.Equal(0, distribution.UpperQuantile(1));
        Assert.Equal(trials, distribution.UpperQuantile(0));
    }

    [Theory]
    [InlineData(5e-324)]
    [InlineData(1e-20)]
    [InlineData(0.1)]
    [InlineData(0.3)]
    [InlineData(0.32)]
    [InlineData(0.5)]
    [InlineData(0.9)]
    [InlineData(0.9999999999999999)]
    public void OneTrialGivesBackItsProbability(double probability)
    {
        var distribution = new BinomialDistribution(1, probability);
        Assert.Equal(1.0 - probability, distribution.Probability(0));
        Assert.Equal(1.0 - probability, distribution.CumulativeProbability(0));
        Assert.Equal(probability, distribution.UpperProbability(0));
        Assert.Equal(probability, distribution.Probability(1));
        Assert.Equal(0, distribution.UpperQuantile(probability));
        Assert.Equal(1, distribution.UpperQuantile(Math.BitDecrement(probability)));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(99)]
    [InlineData(1_000_001)]
    [InlineData(int.MaxValue)]
    public void TheMedianOfAnOddNumberOfFairTrialsIsTheLowerOfTheTwoMiddleCounts(int trials)
    {
        var distribution = new BinomialDistribution(trials, 0.5);
        var middle = trials / 2;
        Assert.Equal(0.5, distribution.CumulativeProbability(middle));
        Assert.Equal(0.5, distribution.UpperProbability(middle));
        Assert.Equal(middle, distribution.Quantile(0.5));
        Assert.Equal(middle, distribution.UpperQuantile(0.5));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(13)]
    [InlineData(121)]
    [InlineData(1_000_001)]
    [InlineData(int.MaxValue)]
    public void TheMedianNeverFallsWhenTheSuccessProbabilityPassesAHalf(int trials)
    {
        // The exact probability of the middle count or less is above a half before that point, and below it after.
        var middle = trials / 2;
        var before = new BinomialDistribution(trials, Math.BitDecrement(0.5));
        var after = new BinomialDistribution(trials, Math.BitIncrement(0.5));
        Assert.True(before.CumulativeProbability(middle) >= 0.5);
        Assert.True(before.UpperProbability(middle) <= 0.5);
        Assert.True(after.CumulativeProbability(middle) < 0.5);
        Assert.True(after.UpperProbability(middle) > 0.5);
        Assert.Equal(middle, before.Quantile(0.5));
        Assert.Equal(middle, before.UpperQuantile(0.5));
        Assert.Equal(middle + 1, after.Quantile(0.5));
        Assert.Equal(middle + 1, after.UpperQuantile(0.5));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 2)]
    [InlineData(3, 2)]
    [InlineData(3, 3)]
    [InlineData(5, 4)]
    public void TailsThatADoubleCanHoldAreExact(int parts, int power)
    {
        var probability = Math.ScaleB(parts, -power);
        var failureParts = (1L << power) - parts;

        // Add one trial at a time. The weights are integers over 2 to the power times the trials, which stays below 2^53.
        long[] weights = [1];

        for (var trials = 1; power * trials <= 52; trials++)
        {
            var next = new long[trials + 1];

            for (var k = 0; k < trials; k++)
            {
                next[k] += weights[k] * failureParts;
                next[k + 1] += weights[k] * parts;
            }

            weights = next;
            var distribution = new BinomialDistribution(trials, probability);
            var sum = 0L;

            for (var k = 0; k < trials; k++)
            {
                sum += weights[k];
                var lower = Math.ScaleB(sum, -power * trials);
                var upper = 1.0 - lower;
                Assert.Equal(Math.ScaleB(weights[k], -power * trials), distribution.Probability(k));
                Assert.Equal(lower, distribution.CumulativeProbability(k));
                Assert.Equal(upper, distribution.UpperProbability(k));
                Assert.Equal(k, distribution.Quantile(lower));
                Assert.Equal(k, distribution.UpperQuantile(upper));
            }
        }
    }

    [Theory]
    [InlineData(5141)]
    [InlineData(5147)]
    public void TheSmallerTailAtTheMiddleRoundsOnlyOnce(int trials)
    {
        // Summing C(n, j) 3^(n − j) for j > n/2 as integers and dividing by 4^n gives 1.364 and 0.575
        // times double.Epsilon, respectively. One count earlier these upper tails exceed 4 and 1.7 times it.
        var middle = trials / 2;
        var fewer = new BinomialDistribution(trials, 0.25);
        var more = new BinomialDistribution(trials, 0.75);
        Assert.Equal(double.Epsilon, fewer.UpperProbability(middle));
        Assert.Equal(double.Epsilon, more.CumulativeProbability(middle));
        Assert.Equal(middle, fewer.UpperQuantile(double.Epsilon));
        Assert.Equal(middle, more.Quantile(double.Epsilon));
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(1_000_000)]
    [InlineData(1_687_310_042)]
    public void TheMiddleCountOfAnEvenNumberOfFairTrialsLeavesTwoEqualTails(int trials)
    {
        var distribution = new BinomialDistribution(trials, 0.5);
        var middle = trials / 2;
        var tail = 0.5 * (1.0 - distribution.Probability(middle));
        Assert.Equal(tail, distribution.UpperProbability(middle), 1e-15);
        Assert.Equal(tail, distribution.CumulativeProbability(middle - 1), 1e-15);
    }

    [Fact]
    public void ACountAtTheMeanOfTheTailsIsNotTheMedianUnlessTheTrialsAreFair()
    {
        // Here 8 times a quarter is 2, so nothing is left over, but the tails do not mirror each other. The probability
        // of one success or none in seven trials is (3^7 + 7 × 3^6) / 4^7.
        var distribution = new BinomialDistribution(7, 0.25);
        Assert.Equal(7290.0 / 16384.0, distribution.CumulativeProbability(1), 1e-15);
        Assert.Equal(9094.0 / 16384.0, distribution.UpperProbability(1), 1e-15);
        Assert.Equal(2, distribution.Quantile(0.5));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(7)]
    [InlineData(40)]
    [InlineData(1000)]
    public void ATailWithOneCountIsTheProbabilityOfThatCount(int trials)
    {
        for (var i = 1; i < 100; i++)
        {
            var distribution = new BinomialDistribution(trials, i / 100.0);
            Assert.Equal(distribution.Probability(0), distribution.CumulativeProbability(0));
            Assert.Equal(distribution.Probability(trials), distribution.UpperProbability(trials - 1));
        }
    }

    [Theory]
    [InlineData(1, 0.3)]
    [InlineData(2, 0.5)]
    [InlineData(9, 0.5)]
    [InlineData(30, 1e-9)]
    [InlineData(30, 0.05)]
    [InlineData(200, 0.4)]
    [InlineData(200, 0.99)]
    [InlineData(3000, 0.02)]
    public void AQuantileGivesBackItsCount(int trials, double probability)
    {
        var distribution = new BinomialDistribution(trials, probability);
        var (firstLower, firstUpper) = (0, 0);

        for (var k = 0; k <= trials; k++)
        {
            var lower = distribution.CumulativeProbability(k);
            var upper = distribution.UpperProbability(k);

            // Neighbors can round to the same probability. The answer is then the first of them.
            firstLower = k > 0 && lower == distribution.CumulativeProbability(k - 1) ? firstLower : k;
            firstUpper = k > 0 && upper == distribution.UpperProbability(k - 1) ? firstUpper : k;

            // The largest count alone reaches these exactly, even when the probability rounds to them. In the same way,
            // the smallest count alone answers for the other end.
            Assert.Equal(lower == 1.0 ? trials : lower == 0.0 ? 0 : firstLower, distribution.Quantile(lower));
            Assert.Equal(upper == 0.0 ? trials : upper == 1.0 ? 0 : firstUpper, distribution.UpperQuantile(upper));
        }
    }

    [Theory]
    [InlineData(12, 0.4)]
    [InlineData(5000, 0.999)]
    [InlineData(int.MaxValue, 1e-9)]
    [InlineData(int.MaxValue, 0.6)]
    public void AQuantileIsTheSmallestCountThatReachesItsProbability(int trials, double success)
    {
        var distribution = new BinomialDistribution(trials, success);
        double[] probabilities =
            [5e-324, 1e-310, 1e-300, 1e-50, 1e-9, 0.01, 0.3, 0.5, 0.500001, 0.8, 0.999, 1 - 1e-12, Math.BitDecrement(1.0)];

        foreach (var probability in probabilities)
        {
            var lower = distribution.Quantile(probability);
            Assert.True(distribution.CumulativeProbability(lower) >= probability);
            Assert.True(lower == 0 || distribution.CumulativeProbability(lower - 1) < probability);

            var upper = distribution.UpperQuantile(probability);
            Assert.True(distribution.UpperProbability(upper) <= probability);
            Assert.True(upper == 0 || distribution.UpperProbability(upper - 1) > probability);
        }
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.0000000000000002)]
    [InlineData(double.NaN)]
    public void AProbabilityOutsideZeroToOneIsRefused(double probability)
    {
        var distribution = new BinomialDistribution(4, 0.5);
        Assert.Throws<ArgumentOutOfRangeException>(nameof(probability), () => distribution.Quantile(probability));
        Assert.Throws<ArgumentOutOfRangeException>(nameof(probability), () => distribution.UpperQuantile(probability));
    }

    [Theory]
    [InlineData(0, 0.5)]
    [InlineData(1, 0.3)]
    [InlineData(20, 0.1)]
    [InlineData(20, 0.9)]
    [InlineData(1000, 0.4)]
    [InlineData(int.MaxValue, 0.6)]
    public void SamplesAreTheCountsOfNextBinomial(int trials, double probability)
    {
        var distribution = new BinomialDistribution(trials, probability);
        var source = new Philox(421);
        var expected = Enumerable.Range(0, 200).Select(_ => source.NextBinomial(trials, probability)).ToArray();
        var next = source.NextUInt64();

        var one = new Philox(421);
        Assert.Equal(expected, Enumerable.Range(0, 200).Select(_ => distribution.Sample(one)));
        Assert.Equal(next, one.NextUInt64());

        var array = new Philox(421);
        Assert.Equal(expected, distribution.Sample(200, array));
        Assert.Equal(next, array.NextUInt64());

        var span = new Philox(421);
        var values = new int[200];
        distribution.Sample(values.AsSpan(), span);
        Assert.Equal(expected, values);
        Assert.Equal(next, span.NextUInt64());

        var tensor = new Philox(421);
        var cells = new int[200];
        distribution.Sample(cells.AsTensorSpan([10, 20]), tensor);
        Assert.Equal(expected, cells);
        Assert.Equal(next, tensor.NextUInt64());
    }
}
