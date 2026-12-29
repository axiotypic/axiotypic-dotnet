// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

public sealed class PoissonDistributionTests
{
    [Fact]
    public void TheMomentsComeFromTheMean()
    {
        var distribution = new PoissonDistribution(6.25);
        Assert.Equal(6.25, distribution.Mean);
        Assert.Equal(6.25, distribution.Variance);
        Assert.Equal(2.5, distribution.StandardDeviation);
    }

    [Theory]
    [InlineData(-1.0)]
    [InlineData(-5e-324)]
    [InlineData(2147483647.0000002)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NaN)]
    public void AMeanThatNextPoissonRefusesIsRefused(double mean)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Philox(1).NextPoisson(mean));
        var exception = Assert.Throws<ArgumentOutOfRangeException>(nameof(mean), () => new PoissonDistribution(mean));
        Assert.Equal(mean, exception.ActualValue);
    }

    [Fact]
    public void ProbabilitiesMatchACalculationByHand()
    {
        // With a mean of 2 the probabilities are exp(-2) times 1, 2, 2, 4/3 and 2/3.
        var distribution = new PoissonDistribution(2);
        double[] weights = [1, 2, 2, 4.0 / 3.0, 2.0 / 3.0];
        var sum = 0.0;

        for (var k = 0; k < weights.Length; k++)
        {
            var expected = weights[k] * Math.Exp(-2);
            sum += expected;
            Assert.Equal(expected, distribution.Probability(k), 1e-15);
            Assert.Equal(Math.Log(expected), distribution.LogProbability(k), 1e-14);
            Assert.Equal(sum, distribution.CumulativeProbability(k), 1e-15);
            Assert.Equal(1.0 - sum, distribution.UpperProbability(k), 1e-15);
        }
    }

    [Theory]
    [InlineData(3e-09, 2.9999999955e-09)]
    [InlineData(2e-08, 1.99999998e-08)]
    [InlineData(1e-05, 9.999950000166666e-06)]
    [InlineData(0.001, 0.0009995001666250085)]
    public void AnyEventsAtAllKeepTheDigitsOfASmallMean(double mean, double expected)
    {
        // These are 1 - exp(-mean) to 50 digits. The formula changes at 1e-8.
        Assert.Equal(expected, new PoissonDistribution(mean).UpperProbability(0), 4e-16 * expected);
    }

    [Fact]
    public void TheReadmeExampleHasTheseResults()
    {
        // These are SciPy's.
        var calls = new PoissonDistribution(mean: 6);
        Assert.Equal(0.04130309341233764, calls.Probability(10), 1e-15);
        Assert.Equal(0.042620923582538, calls.UpperProbability(10), 1e-15);
        Assert.Equal(0.08392401699487584, calls.UpperProbability(9), 1e-15);
        Assert.Equal(12, calls.UpperQuantile(0.01));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMeanOfZeroAlwaysGivesZero(bool isNegative)
    {
        var distribution = new PoissonDistribution(isNegative ? -0.0 : 0.0);
        Assert.Equal(0.0, distribution.StandardDeviation);
        Assert.Equal(1.0, distribution.Probability(0));
        Assert.Equal(BitConverter.DoubleToInt64Bits(0.0), BitConverter.DoubleToInt64Bits(distribution.LogProbability(0)));
        Assert.Equal(1.0, distribution.CumulativeProbability(0));
        Assert.Equal(0.0, distribution.UpperProbability(0));

        foreach (var k in new[] { 1, int.MaxValue })
        {
            Assert.Equal(0.0, distribution.Probability(k));
            Assert.Equal(double.NegativeInfinity, distribution.LogProbability(k));
            Assert.Equal(1.0, distribution.CumulativeProbability(k));
            Assert.Equal(0.0, distribution.UpperProbability(k));
        }

        foreach (var probability in new[] { 0.0, double.Epsilon, 0.5, 1.0 })
        {
            Assert.Equal(0, distribution.Quantile(probability));
            Assert.Equal(0, distribution.UpperQuantile(probability));
        }

        Assert.Equal(new int[5], distribution.Sample(5, new Philox(3)));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(4.0)]
    [InlineData(2147483647.0)]
    public void ACountBelowZeroIsNotPossible(double mean)
    {
        var distribution = new PoissonDistribution(mean);

        foreach (var k in new[] { -1, int.MinValue })
        {
            Assert.Equal(0.0, distribution.Probability(k));
            Assert.Equal(double.NegativeInfinity, distribution.LogProbability(k));
            Assert.Equal(0.0, distribution.CumulativeProbability(k));
            Assert.Equal(1.0, distribution.UpperProbability(k));
        }
    }

    [Fact]
    public void TheLargestCountIsHandled()
    {
        var distribution = new PoissonDistribution(4);
        Assert.Equal(0.0, distribution.Probability(int.MaxValue));
        Assert.True(double.IsFinite(distribution.LogProbability(int.MaxValue)));
        Assert.Equal(1.0, distribution.CumulativeProbability(int.MaxValue));
        Assert.Equal(0.0, distribution.UpperProbability(int.MaxValue));
    }

    [Theory]
    [InlineData(1e-9)]
    [InlineData(0.3)]
    [InlineData(1.0)]
    [InlineData(6.5)]
    [InlineData(59.0)]
    [InlineData(60.0)]
    [InlineData(250.0)]
    [InlineData(3000.0)]
    public void AQuantileGivesBackItsCount(double mean)
    {
        var distribution = new PoissonDistribution(mean);
        var last = (int)(mean + (45.0 * Math.Sqrt(mean)) + 250.0);
        var (firstLower, firstUpper) = (0, 0);

        for (var k = 0; k <= last; k++)
        {
            var lower = distribution.CumulativeProbability(k);
            var upper = distribution.UpperProbability(k);

            // Neighbors can round to the same probability. The answer is then the first of them.
            firstLower = k > 0 && lower == distribution.CumulativeProbability(k - 1) ? firstLower : k;
            firstUpper = k > 0 && upper == distribution.UpperProbability(k - 1) ? firstUpper : k;

            // No count reaches these exactly, even when the probability rounds to them.
            if (lower < 1.0)
            {
                Assert.Equal(firstLower, distribution.Quantile(lower));
            }

            if (upper > 0.0)
            {
                Assert.Equal(firstUpper, distribution.UpperQuantile(upper));
            }
        }

        // Without this the loop could stop before either tail runs out.
        Assert.Equal(1.0, distribution.CumulativeProbability(last));
        Assert.Equal(0.0, distribution.UpperProbability(last));
    }

    [Theory]
    [InlineData(1e-300)]
    [InlineData(0.4)]
    [InlineData(12.0)]
    [InlineData(5000.0)]
    [InlineData(2e9)]
    public void AQuantileIsTheSmallestCountThatReachesItsProbability(double mean)
    {
        var distribution = new PoissonDistribution(mean);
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
    [InlineData(5e-324)]
    [InlineData(4.0)]
    [InlineData(2147483647.0)]
    public void TheEndsOfTheRangeOfProbabilitiesHaveAnAnswerOrThrow(double mean)
    {
        var distribution = new PoissonDistribution(mean);
        Assert.Equal(0, distribution.Quantile(0));
        Assert.Equal(0, distribution.UpperQuantile(1));

        // No count has a cumulative probability of exactly 1.
        Assert.Throws<OverflowException>(() => distribution.Quantile(1));
        Assert.Throws<OverflowException>(() => distribution.UpperQuantile(0));
    }

    [Fact]
    public void AQuantileAboveTheLargestIntThrows()
    {
        var distribution = new PoissonDistribution(int.MaxValue);
        Assert.InRange(distribution.Quantile(0.49), int.MaxValue - 47_000, int.MaxValue);
        Assert.Throws<OverflowException>(() => distribution.Quantile(0.51));
        Assert.Throws<OverflowException>(() => distribution.UpperQuantile(0.49));
        Assert.Throws<OverflowException>(() => distribution.UpperQuantile(1e-300));
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.0000000000000002)]
    [InlineData(double.NaN)]
    public void AProbabilityOutsideZeroToOneIsRefused(double probability)
    {
        var distribution = new PoissonDistribution(4);
        Assert.Throws<ArgumentOutOfRangeException>(nameof(probability), () => distribution.Quantile(probability));
        Assert.Throws<ArgumentOutOfRangeException>(nameof(probability), () => distribution.UpperQuantile(probability));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.7)]
    [InlineData(9.99)]
    [InlineData(10.0)]
    [InlineData(1e6)]
    public void SamplesAreTheCountsOfNextPoisson(double mean)
    {
        var distribution = new PoissonDistribution(mean);
        var source = new Philox(421);
        var expected = Enumerable.Range(0, 200).Select(_ => source.NextPoisson(mean)).ToArray();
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

        // The tensor uses every other element of its storage.
        var tensor = new Philox(421);
        var storage = new int[400];
        distribution.Sample(storage.AsTensorSpan([10, 20], [40, 2]), tensor);
        Assert.Equal(expected, storage.Where((_, i) => i % 2 == 0));
        Assert.All(storage.Where((_, i) => i % 2 == 1), v => Assert.Equal(0, v));
        Assert.Equal(next, tensor.NextUInt64());
    }

    [Fact]
    public void InvalidSamplingArgumentsConsumeNoDraws()
    {
        var distribution = new PoissonDistribution(4);
        var rng = new Philox(5);
        var values = new int[6];
        Assert.Throws<ArgumentNullException>("rng", () => distribution.Sample(null!));
        Assert.Throws<ArgumentNullException>("rng", () => distribution.Sample(3, null!));
        Assert.Throws<ArgumentNullException>("rng", () => distribution.Sample(values.AsSpan(), null!));
        Assert.Throws<ArgumentOutOfRangeException>("count", () => distribution.Sample(-1, rng));
        Assert.Throws<NumericsArgumentException>(() => distribution.Sample(values.AsTensorSpan([2, 3], [0, 1]), rng));
        Assert.Equal(new int[6], values);
        Assert.Equal(new Philox(5).NextUInt64(), rng.NextUInt64());
    }
}
