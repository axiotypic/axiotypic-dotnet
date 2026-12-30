// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

public sealed class NegativeBinomialDistributionTests
{
    private const double Step = 1.0 / (1L << 53);

    // From this precision up the class uses the Poisson distribution.
    private static readonly double s_poissonPrecision = Math.ScaleB(1.0, 115);

    [Theory]
    [InlineData(6.0, 3.0, 18.0)]
    [InlineData(2.0, 1.0, 6.0)]
    [InlineData(5.0, 2.5, 15.0)]
    [InlineData(0.0, 3.0, 0.0)]
    public void TheVarianceIsTheMeanPlusItsSquareOverThePrecision(double mean, double precision, double variance)
    {
        var distribution = new NegativeBinomialDistribution(mean, precision);
        Assert.Equal(mean, distribution.Mean);
        Assert.Equal(precision, distribution.Precision);
        Assert.Equal(variance, distribution.Variance);
        Assert.Equal(Math.Sqrt(variance), distribution.StandardDeviation);
    }

    [Fact]
    public void TheVarianceKeepsItsSizeWhenAPartOfItDoesNotFit()
    {
        // The square of the first mean is too small for a double. The second mean over its precision is too large.
        Assert.Equal(1e-100, new NegativeBinomialDistribution(1e-200, 1e-300).Variance, 1e-115);
        var (mean, precision) = (Math.ScaleB(1.0, -30), Math.ScaleB(1.0, -1060));
        Assert.Equal(Math.ScaleB(1.0, 1000), new NegativeBinomialDistribution(mean, precision).Variance);
        Assert.Equal(double.PositiveInfinity, new NegativeBinomialDistribution(1.0, double.Epsilon).Variance);
    }

    [Fact]
    public void TheStandardDeviationIsFiniteWhenTheVarianceIsNot()
    {
        // The square of the mean over the precision is 1e310, and the mean adds nothing to it.
        var distribution = new NegativeBinomialDistribution(1e5, 1e-300);
        Assert.Equal(double.PositiveInfinity, distribution.Variance);
        AssertRelative(1e155, distribution.StandardDeviation);

        // The smallest double is 2⁻¹⁰⁷⁴.
        AssertRelative(Math.ScaleB(1.0, 537), new NegativeBinomialDistribution(1.0, double.Epsilon).StandardDeviation);
    }

    [Theory]
    [InlineData(-1.0)]
    [InlineData(-5e-324)]
    [InlineData(2147483647.0000002)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NaN)]
    public void AMeanOutsideTheRangeOfCountsIsRefused(double mean)
    {
        var exception = Assert.Throws<ArgumentOutOfRangeException>(
            nameof(mean), () => new NegativeBinomialDistribution(mean, 3.0));
        Assert.Equal(mean, exception.ActualValue);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-3.0)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NaN)]
    public void APrecisionThatIsNotPositiveAndFiniteIsRefused(double precision)
    {
        foreach (var mean in new[] { 0.0, 6.0 })
        {
            var exception = Assert.Throws<ArgumentOutOfRangeException>(
                nameof(precision), () => new NegativeBinomialDistribution(mean, precision));
            Assert.Equal(precision, exception.ActualValue);
        }
    }

    [Fact]
    public void ProbabilitiesMatchACalculationByHand()
    {
        // A trial succeeds with probability 1/3. The probability of k failures before the third success is
        // (k + 1)(k + 2) / 2 times (1/3)³ (2/3)ᵏ. These are the numerators over 2187.
        var distribution = new NegativeBinomialDistribution(mean: 6, precision: 3);
        int[] weights = [81, 162, 216, 240, 240, 224];
        var sum = 0;

        for (var k = 0; k < weights.Length; k++)
        {
            sum += weights[k];
            AssertRelative(weights[k] / 2187.0, distribution.Probability(k));
            AssertRelative(sum / 2187.0, distribution.CumulativeProbability(k));
            AssertRelative((2187 - sum) / 2187.0, distribution.UpperProbability(k));
            Assert.Equal(Math.Log(weights[k] / 2187.0), distribution.LogProbability(k), 1e-14);
        }

        AssertRelative(1.0 / 27.0, distribution.Probability(0));
    }

    [Theory]
    [InlineData(6.0, 3.0)]
    [InlineData(6.0, 2.5)]
    [InlineData(2.0, 0.25)]
    [InlineData(40.0, 7.75)]
    [InlineData(1.5, 0.5)]
    [InlineData(3.5, 4.5)]
    [InlineData(301.5, 100.5)]
    [InlineData(2.5, 2.5)]
    [InlineData(0.5, 1.5)]
    public void NeighboringProbabilitiesHaveTheRatioOfTheDefinition(double mean, double precision)
    {
        // What lies above the last of these is negligible next to the tail at 200.
        var distribution = new NegativeBinomialDistribution(mean, precision);
        var probabilities = new double[800];
        probabilities[0] = Math.Pow(precision / (precision + mean), precision);

        for (var k = 1; k < probabilities.Length; k++)
        {
            probabilities[k] = probabilities[k - 1] * ((k - 1 + precision) / k * (mean / (precision + mean)));
        }

        var sum = 0.0;

        for (var k = 0; k <= 200; k++)
        {
            // Each step here rounds about six times. The upper tail adds later terms, but few of them matter.
            var rounding = 6.0 * k;
            sum += probabilities[k];
            AssertRelative(probabilities[k], distribution.Probability(k), rounding);
            AssertRelative(sum, distribution.CumulativeProbability(k), rounding);
            AssertRelative(probabilities[(k + 1)..].Reverse().Sum(), distribution.UpperProbability(k), 2.0 * rounding);
        }
    }

    [Theory]
    [InlineData(510.0, 2.0)]
    [InlineData(567.0, 9.0)]
    [InlineData(1530.0, 6.0)]
    [InlineData(301.5, 100.5)]
    public void CountsFarBelowTheMeanKeepTheirLowerTail(double mean, double precision)
    {
        // The probability of a success is a power of two here, so the class sums integers until they need too many bits.
        var distribution = new NegativeBinomialDistribution(mean, precision);
        var probability = Math.Pow(precision / (precision + mean), precision);
        var sum = 0.0;

        for (var k = 0; k <= 60; k++)
        {
            sum += probability;
            AssertRelative(sum, distribution.CumulativeProbability(k), 6.0 * k);
            probability *= (k + precision) / (k + 1) * (mean / (precision + mean));
        }
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    [InlineData(3.0)]
    [InlineData(0.01)]
    [InlineData(1234.5)]
    public void APrecisionOfOneGivesAGeometricDistributionThatStartsAtZero(double mean)
    {
        var distribution = new NegativeBinomialDistribution(mean, precision: 1);
        var logFailure = -GammaFunctions.LogOnePlus(1.0 / mean);

        foreach (var k in new[] { 0, 1, 2, 7, 30, 700 })
        {
            var upper = Math.Exp((k + 1) * logFailure);
            AssertRelative(Math.Exp(k * logFailure) / (1.0 + mean), distribution.Probability(k));
            AssertRelative(upper, distribution.UpperProbability(k));
            AssertRelative(GammaFunctions.OneMinusExpNegative(Math.Min(-(k + 1) * logFailure, 50.0)),
                distribution.CumulativeProbability(k));
        }
    }

    [Fact]
    public void AFairGeometricCountKeepsItsCutoffs()
    {
        // More than k failures come before the first success if k + 1 trials fail.
        var distribution = new NegativeBinomialDistribution(1, 1);

        for (var k = 0; k <= 1073; k++)
        {
            var tail = Math.ScaleB(1.0, -(k + 1));
            Assert.Equal(tail, distribution.UpperProbability(k));
            Assert.Equal(k, distribution.UpperQuantile(tail));
        }
    }

    [Fact]
    public void FairTrialsKeepTheirMedian()
    {
        // Before success number r, fewer than r failures are as likely as r or more. A rounding could move the answer.
        // The last two need more trials than an int can count.
        foreach (var successes in Enumerable.Range(1, 500).Append((1 << 30) + 1).Append(int.MaxValue))
        {
            var distribution = new NegativeBinomialDistribution(successes, successes);
            Assert.Equal(0.5, distribution.CumulativeProbability(successes - 1));
            Assert.Equal(0.5, distribution.UpperProbability(successes - 1));
            Assert.Equal(successes - 1, distribution.Quantile(0.5));
            Assert.Equal(successes - 1, distribution.UpperQuantile(0.5));
        }
    }

    [Theory]
    [InlineData(false, 3.0)]
    [InlineData(true, 3.0)]
    [InlineData(false, 0.2)]
    [InlineData(false, 5e-324)]
    [InlineData(true, 1e300)]
    public void AMeanOfZeroAlwaysGivesZero(bool isNegative, double precision)
    {
        var distribution = new NegativeBinomialDistribution(isNegative ? -0.0 : 0.0, precision);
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

        var rng = new Philox(3);
        Assert.Equal(new int[5], distribution.Sample(5, rng));
        Assert.Equal(new Philox(3).NextUInt64(), rng.NextUInt64());
    }

    [Theory]
    [InlineData(0.0, 3.0)]
    [InlineData(6.0, 3.0)]
    [InlineData(6.0, 2.5)]
    [InlineData(6.0, 0.1)]
    [InlineData(2147483647.0, 1e300)]
    public void ACountBelowZeroIsNotPossible(double mean, double precision)
    {
        var distribution = new NegativeBinomialDistribution(mean, precision);

        foreach (var k in new[] { -1, int.MinValue })
        {
            Assert.Equal(0.0, distribution.Probability(k));
            Assert.Equal(double.NegativeInfinity, distribution.LogProbability(k));
            Assert.Equal(0.0, distribution.CumulativeProbability(k));
            Assert.Equal(1.0, distribution.UpperProbability(k));
        }
    }

    [Theory]
    [InlineData(6.0, 3.0)]
    [InlineData(6.0, 2.0)]
    [InlineData(6.0, 2.5)]
    [InlineData(6.0, 0.1)]
    [InlineData(6.0, 1e300)]
    public void TheLargestCountIsHandled(double mean, double precision)
    {
        var distribution = new NegativeBinomialDistribution(mean, precision);
        Assert.Equal(0.0, distribution.Probability(int.MaxValue));
        Assert.InRange(distribution.LogProbability(int.MaxValue), -double.MaxValue, -1e7);
        Assert.Equal(1.0, distribution.CumulativeProbability(int.MaxValue));
        Assert.Equal(0.0, distribution.UpperProbability(int.MaxValue));
    }

    [Fact]
    public void TheSmallestParametersKeepTheirDigits()
    {
        // To first order in the precision r, the probability of more than zero is r ln(1 + mean / r), and that of one is
        // r times the probability of a failure. Here that is a half.
        var distribution = new NegativeBinomialDistribution(1e-300, 1e-300);
        Assert.Equal(1.0, distribution.CumulativeProbability(1));
        AssertRelative(1e-300 * Math.Log(2.0), distribution.UpperProbability(0));
        AssertRelative(0.5e-300, distribution.Probability(1));
        AssertRelative(1e-300 * (Math.Log(2.0) - 0.5), distribution.UpperProbability(1));

        // A count over this precision is too large for a double.
        var subnormal = new NegativeBinomialDistribution(1e-310, 1e-310);
        AssertRelative(1e-310 * (Math.Log(2.0) - 0.5), subnormal.UpperProbability(1));
        Assert.Equal(1.0, subnormal.CumulativeProbability(1));
        Assert.Equal(0.0, new NegativeBinomialDistribution(double.Epsilon, double.Epsilon).UpperProbability(1));

        // The smallest double. The logarithm is about 745.
        var tiny = new NegativeBinomialDistribution(3.0, double.Epsilon);
        var expected = Math.Round(Math.Log(3.0) - Math.Log(double.Epsilon));
        Assert.InRange(tiny.UpperProbability(0) / double.Epsilon, expected - 2.0, expected + 2.0);
        Assert.Equal(1.0, tiny.CumulativeProbability(0));
        Assert.Equal(0, tiny.Quantile(Math.BitDecrement(1.0)));
        Assert.Equal(new int[20], tiny.Sample(20, new Philox(8)));
    }

    [Theory]
    [InlineData(1e-300, 1e10)]
    [InlineData(1e-300, 1e25)]
    [InlineData(1e-315, 0.5)]
    [InlineData(1e-315, 0.25)]
    public void AFailureTooRareForANormalNumberKeepsTheProbabilityOfOne(double mean, double precision)
    {
        // The next term is the square of the mean, which is too small for a double. The logarithms of the probabilities of
        // one and two failures are ln(m) and 2 ln(m) + ln((1 + 1 / r) / 2) for a mean m and a precision r.
        var distribution = new NegativeBinomialDistribution(mean, precision);
        AssertRelative(mean, distribution.Probability(1));
        AssertRelative(mean, distribution.UpperProbability(0));
        Assert.Equal(Math.Log(mean), distribution.LogProbability(1), 1e-11);
        Assert.Equal(
            (2.0 * Math.Log(mean)) + Math.Log(0.5 + (0.5 / precision)), distribution.LogProbability(2), 1e-11);
        Assert.Equal(0.0, distribution.Probability(2));
        Assert.Equal((1.0, 0.0), (distribution.CumulativeProbability(1), distribution.UpperProbability(1)));
    }

    [Fact]
    public void ALargeCountWithASmallPrecisionKeepsItsDigits()
    {
        // The logarithms of the count and of the probability of a success are about 18 and -18, and only their sum matters.
        // Rounding them one at a time would lose 81 steps here. discrete_distributions.py gives the expected value.
        var distribution = new NegativeBinomialDistribution(4208288.829403409, 0.05899951960754881);
        const double Expected = 0.0161514866233916645;
        Assert.Equal(Expected, distribution.UpperProbability(64294411), 32.0 * Step * Expected);
    }

    [Theory]
    [InlineData(1e4)]
    [InlineData(1e6)]
    [InlineData(1e8)]
    public void ProbabilitiesApproachThePoissonOnesAsThePrecisionGrows(double precision)
    {
        var distribution = new NegativeBinomialDistribution(6, precision);
        var poisson = new PoissonDistribution(6);

        for (var k = 0; k <= 30; k++)
        {
            // Expand the logarithms of the definition in powers of one over the precision. The terms after the first add up
            // to less than k³/6 + 18k + 72 over its square, which is 5112 for the largest count here.
            var difference = distribution.LogProbability(k) - poisson.LogProbability(k);
            var first = (((k - 6.0) * (k - 6.0)) - k) / (2.0 * precision);
            Assert.Equal(first, difference, (5112.0 / precision / precision) + 1e-12);
        }
    }

    [Fact]
    public void TheChangeToThePoissonDistributionMovesNoProbability()
    {
        foreach (var mean in new[] { 1e-300, 0.3, 60.5, 1e6, int.MaxValue })
        {
            var poisson = new PoissonDistribution(mean);
            var below = new NegativeBinomialDistribution(mean, Math.BitDecrement(s_poissonPrecision));
            var above = new NegativeBinomialDistribution(mean, s_poissonPrecision);
            var spread = 3.0 * poisson.StandardDeviation;

            foreach (var k in new[] { mean - spread, mean, mean + spread }.Select(x => (int)Math.Clamp(x, 0.0, int.MaxValue)))
            {
                Assert.Equal(poisson.Probability(k), above.Probability(k));
                Assert.Equal(poisson.LogProbability(k), above.LogProbability(k));
                Assert.Equal(poisson.CumulativeProbability(k), above.CumulativeProbability(k));
                Assert.Equal(poisson.UpperProbability(k), above.UpperProbability(k));
                AssertRelative(poisson.Probability(k), below.Probability(k));
                AssertRelative(poisson.CumulativeProbability(k), below.CumulativeProbability(k));
                AssertRelative(poisson.UpperProbability(k), below.UpperProbability(k));
            }
        }
    }

    [Theory]
    [InlineData(6.0, 3.0)]
    [InlineData(1.0, 1.0)]
    [InlineData(6.0, 2.5)]
    [InlineData(0.3, 0.1)]
    [InlineData(250.0, 40.0)]
    [InlineData(1e-9, 0.7)]
    public void AQuantileGivesBackItsCount(double mean, double precision)
    {
        var distribution = new NegativeBinomialDistribution(mean, precision);
        var (firstLower, firstUpper) = (0, 0);
        var (previousLower, previousUpper) = (0.0, 1.0);
        var k = 0;

        while (previousUpper > 0.0)
        {
            var lower = distribution.CumulativeProbability(k);
            var upper = distribution.UpperProbability(k);

            // Neighbors can round to the same probability. The answer is then the first of them.
            firstLower = lower == previousLower ? firstLower : k;
            firstUpper = upper == previousUpper ? firstUpper : k;

            // No count reaches these exactly, even when the probability rounds to them.
            if (lower < 1.0)
            {
                Assert.Equal(firstLower, distribution.Quantile(lower));
            }

            if (upper > 0.0)
            {
                Assert.Equal(firstUpper, distribution.UpperQuantile(upper));
            }

            (previousLower, previousUpper) = (lower, upper);
            k++;
        }

        Assert.Equal(1.0, previousLower);
    }

    [Theory]
    [InlineData(1e-300, 2.0)]
    [InlineData(0.4, 1e-6)]
    [InlineData(12.0, 0.3)]
    [InlineData(12.0, 4.0)]
    [InlineData(5000.0, 0.7)]
    [InlineData(5000.0, 1e9)]
    [InlineData(1e6, 7.5)]
    public void AQuantileIsTheSmallestCountThatReachesItsProbability(double mean, double precision)
    {
        var distribution = new NegativeBinomialDistribution(mean, precision);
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
    [InlineData(5e-324, 3.0)]
    [InlineData(6.0, 3.0)]
    [InlineData(6.0, 0.1)]
    [InlineData(6.0, 1e300)]
    public void TheEndsOfTheRangeOfProbabilitiesHaveAnAnswerOrThrow(double mean, double precision)
    {
        var distribution = new NegativeBinomialDistribution(mean, precision);
        Assert.Equal(0, distribution.Quantile(0));
        Assert.Equal(0, distribution.UpperQuantile(1));

        // No count has a cumulative probability of exactly 1.
        Assert.Throws<OverflowException>(() => distribution.Quantile(1));
        Assert.Throws<OverflowException>(() => distribution.UpperQuantile(0));
    }

    [Fact]
    public void AQuantileAboveTheLargestIntThrows()
    {
        // With a small precision this needs no large mean. One count in about 90,000 is more than the largest int.
        var distribution = new NegativeBinomialDistribution(1000, 1e-6);
        var beyond = distribution.UpperProbability(int.MaxValue);
        Assert.InRange(beyond, 1e-9, 1e-4);
        Assert.InRange(distribution.UpperQuantile(1.01 * beyond), 1, int.MaxValue);
        Assert.Throws<OverflowException>(() => distribution.UpperQuantile(0.99 * beyond));
        Assert.Throws<OverflowException>(() => distribution.Quantile(1.0 - (0.99 * beyond)));
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.0000000000000002)]
    [InlineData(double.NaN)]
    public void AProbabilityOutsideZeroToOneIsRefused(double probability)
    {
        var distribution = new NegativeBinomialDistribution(6, 3);
        Assert.Throws<ArgumentOutOfRangeException>(nameof(probability), () => distribution.Quantile(probability));
        Assert.Throws<ArgumentOutOfRangeException>(nameof(probability), () => distribution.UpperQuantile(probability));
    }

    [Fact]
    public void TheReadmeExampleHasTheseResults()
    {
        // These come from exact fractions, and SciPy agrees.
        var calls = new NegativeBinomialDistribution(mean: 6, precision: 3);
        AssertRelative(1.0 / 27.0, calls.Probability(0));
        AssertRelative(0.13873223932666084, calls.UpperProbability(10));
        Assert.Equal(19, calls.UpperQuantile(0.01));
    }

    [Theory]
    [InlineData(6.0, 2.5, 40)]
    [InlineData(6.0, 3.0, 40)]
    [InlineData(2.0, 0.3, 30)]
    [InlineData(20.0, 50.0, 45)]
    public void DrawsFitTheProbabilities(double mean, double precision, int cells)
    {
        const int Draws = 200_000;
        var distribution = new NegativeBinomialDistribution(mean, precision);
        var expected = Enumerable.Range(0, cells).Select(k => Draws * distribution.Probability(k))
            .Append(Draws * distribution.UpperProbability(cells - 1)).ToArray();
        var observed = new double[expected.Length];

        foreach (var count in distribution.Sample(Draws, new Philox(5124)))
        {
            observed[Math.Min(count, cells)]++;
        }

        Assert.InRange(ChiSquaredTest.GoodnessOfFit<double>(observed, expected).PValue, 0.001, 1.0);
    }

    [Theory]
    [InlineData(6.0, 3.0)]
    [InlineData(6.0, 0.4)]
    [InlineData(1e6, 12.5)]
    [InlineData(6.0, 1e300)]
    public void EveryOverloadReplaysTheSameCounts(double mean, double precision)
    {
        var distribution = new NegativeBinomialDistribution(mean, precision);
        var source = new Philox(421);
        var expected = Enumerable.Range(0, 200).Select(_ => distribution.Sample(source)).ToArray();
        var next = source.NextUInt64();
        Assert.True(expected.Distinct().Count() > 5);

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
    public void ADrawAboveTheLargestIntThrows()
    {
        // About a third of these counts are above the mean, which is the largest int.
        var distribution = new NegativeBinomialDistribution(int.MaxValue, 0.5);
        Assert.Throws<OverflowException>(() => distribution.Sample(100, new Philox(6)));
    }

    [Fact]
    public void ADrawBelowTheLargestIntDoesNotThrow()
    {
        // A uniform draw of a half gives the middle of each distribution. The first two draws give the mean of the Poisson
        // distribution, and the other two its count. The mean is within 1e-6 of the limit, so a rounding could pass it.
        var middle = new ScriptedSource(1UL << 63, 1UL << 63, 1UL << 63, 1UL << 63);
        Assert.Equal(int.MaxValue, new NegativeBinomialDistribution(2147483646.999999, 1e34).Sample(middle));
        Assert.Equal(4, middle.Used);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(6.0)]
    public void InvalidSamplingArgumentsConsumeNoDraws(double mean)
    {
        var distribution = new NegativeBinomialDistribution(mean, 3);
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

    /// <summary>
    /// Allows the steps that <see cref="DiscreteDistributionReferenceTests"/> allows, and more for an expected value that
    /// itself rounds. A step is 2⁻⁵³ of the value.
    /// </summary>
    private static void AssertRelative(double expected, double actual, double extraSteps = 0.0)
    {
        var steps = expected == 0.0 ? 0.0 : 64.0 + (4.0 * Math.Abs(Math.Log(expected))) + extraSteps;
        Assert.Equal(expected, actual, (steps * Step * expected) + (2.0 * double.Epsilon));
    }
}
