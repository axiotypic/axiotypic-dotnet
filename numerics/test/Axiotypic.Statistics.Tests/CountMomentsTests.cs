// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

public sealed class CountMomentsTests
{
    [Fact]
    public void C03GammaPoissonMatchesAnIndependentNegativeBinomialSum()
    {
        var gamma = new GammaDistribution(shape: 2, rate: 1);
        var mixture = CountMoments.MixedPoisson(gamma.Mean, gamma.Variance);
        // Integrating over a Gamma(2, 1) rate gives (k + 1) / 2^(k+2). Beyond 96 the
        // missing contribution to the second moment is below 1e-22.
        double sum = 0, mean = 0, second = 0;
        for (var k = 0; k <= 96; k++)
        {
            var mass = Math.ScaleB(k + 1, -k - 2);
            sum += mass;
            mean += mass * k;
            second += mass * k * k;
        }

        Assert.Equal(1, sum, 1e-12);
        Assert.Equal(mean, mixture.Mean, 1e-12);
        Assert.Equal(second - mean * mean, mixture.Variance, 1e-12);
        Assert.Equal((2.0, 4.0), mixture);
        var fixedRate = new PoissonDistribution(2);
        Assert.Equal(fixedRate.Mean, fixedRate.Variance);
        Assert.Equal((fixedRate.Mean, fixedRate.Variance), CountMoments.MixedPoisson(fixedRate.Mean, 0));
    }

    [Fact]
    public void C03LogNormalMixingAndSharedRatesHaveDifferentImplications()
    {
        // With log variance log(2) and log mean -log(2)/2, the first two raw rate moments are 1 and 2.
        var rates = new LogNormalDistribution(-Math.Log(2) / 2, Math.Sqrt(Math.Log(2)));
        var mixture = CountMoments.MixedPoisson(rates.Mean, rates.Variance);
        Assert.Equal(1, mixture.Mean, 1e-12);
        Assert.Equal(2, mixture.Variance, 1e-12);
        // Given one common rate the sum of two counts has twice the rate. Independent rates
        // instead give twice the variance of a single mixed count.
        var shared = CountMoments.MixedPoisson(2 * rates.Mean, 4 * rates.Variance);
        Assert.Equal(6, shared.Variance, 1e-12);
        var covariance = (shared.Variance - 2 * mixture.Variance) / 2;
        Assert.Equal(1, covariance, 1e-12);
    }

    [Fact]
    public void C03BetaBinomialHasOneRandomProbabilityPerFixedTotal()
    {
        var beta = new BetaDistribution(2, 3);
        var moments = CountMoments.MixedBinomial(4, beta.Mean, beta.Variance);
        // C(4,k) (2)_k (3)_(4-k) / (5)_4 with rising factorials.
        int[] weights = [15, 20, 18, 12, 5];
        Assert.Equal(70, weights.Sum());
        var mean = weights.Select((w, k) => w * k).Sum() / 70.0;
        var second = weights.Select((w, k) => w * k * k).Sum() / 70.0;
        Assert.Equal(mean, moments.Mean, 1e-12);
        Assert.Equal(second - mean * mean, moments.Variance, 1e-12);
        Assert.Equal(moments.Variance, CountMoments.DirichletMultinomialCovariance(4, [2, 3], 0, 0), 1e-12);
        Assert.Equal(-moments.Variance, CountMoments.DirichletMultinomialCovariance(4, [2, 3], 0, 1), 1e-12);
        var binomial = new BinomialDistribution(4, beta.Mean);
        Assert.Equal((binomial.Mean, binomial.Variance), CountMoments.MixedBinomial(4, beta.Mean, 0));
        Assert.Equal((0.0, 0.0), CountMoments.MixedBinomial(0, 0.5, 0.25));
        Assert.Equal((1.0, 0.0), CountMoments.MixedBinomial(1, 1, 0));
        Assert.Equal((5.0, 25.0), CountMoments.MixedBinomial(10, 0.5, 0.25));
    }

    [Fact]
    public void C03DirichletMultinomialCovariancesLeaveTheTotalFixed()
    {
        // A uniform prior on the simplex gives equal mass to all 15 compositions of four.
        var outcomes = new List<int[]>();
        for (var a = 0; a <= 4; a++)
        {
            for (var b = 0; b <= 4 - a; b++)
                outcomes.Add([a, b, 4 - a - b]);
        }

        Assert.Equal(15, outcomes.Count);
        for (var i = 0; i < 3; i++)
        {
            var rowSum = 0.0;
            for (var j = 0; j < 3; j++)
            {
                var expected = outcomes.Average(x => (x[i] - 4.0 / 3) * (x[j] - 4.0 / 3));
                var actual = CountMoments.DirichletMultinomialCovariance(4, [1, 1, 1], i, j);
                Assert.Equal(expected, actual, 1e-12);
                rowSum += actual;
            }

            Assert.Equal(0, rowSum, 1e-12);
        }

        Assert.Equal(0, CountMoments.DirichletMultinomialCovariance(4, [1], 0, 0));
        Assert.Equal(-1, CountMoments.DirichletMultinomialCovariance(4, [double.MaxValue, double.MaxValue], 0, 1));
        Assert.Equal(4e-20, CountMoments.DirichletMultinomialCovariance(4, [1e20, 1], 0, 0), 1e-33);
    }

    [Fact]
    public void DirichletMultinomialPreservesCountsWhoseProbabilityRoundsToZero()
    {
        // The rare category has probability about epsilon / 2. Multiplying by six trials and
        // the factor (6 + 2) / (1 + 2) gives a variance that rounds to eight times epsilon.
        double[] concentrations = [2, double.Epsilon];
        const double variance = 8 * double.Epsilon;
        Assert.Equal(variance, CountMoments.DirichletMultinomialCovariance(6, concentrations, 0, 0));
        Assert.Equal(variance, CountMoments.DirichletMultinomialCovariance(6, concentrations, 1, 1));
        Assert.Equal(-variance, CountMoments.DirichletMultinomialCovariance(6, concentrations, 0, 1));

        // If both concentrations are tiny, the count is nearly always zero or six, with equal chances.
        Assert.Equal(9.0, CountMoments.DirichletMultinomialCovariance(6, [double.Epsilon, double.Epsilon], 0, 0));
    }

    [Fact]
    public void C03DispersionUsesTheUpperTailConditionalOnTheTotal()
    {
        // Sample mean 20, variance 100. Chi-squared on two degrees of freedom has tail exp(-x/2).
        var (index, test) = CountMoments.PoissonDispersion([10, 20, 30]);
        Assert.Equal(5, index);
        Assert.Equal(10, test.Statistic);
        Assert.Equal(2, test.DegreesOfFreedom);
        Assert.Equal(Math.Exp(-5), test.PValue, 1e-12);
        Assert.Equal(1, CountMoments.PoissonDispersion([10, 10, 10]).Test.PValue);
        var none = CountMoments.PoissonDispersion([0, 0, 0]);
        Assert.True(double.IsNaN(none.Index));
        Assert.True(double.IsNaN(none.Test.PValue));
    }

    [Fact]
    public void C03IndependentRateAndObservationStreamsReproduceTheMixtureMean()
    {
        const int draws = 16384;
        var rates = new GammaDistribution(2, 1);
        var prior = new Philox(seed: 637, stream: 0);
        var observations = new Philox(seed: 637, stream: 1);
        var total = 0L;
        for (var i = 0; i < draws; i++)
            total += observations.NextPoisson(rates.Sample(prior));

        Assert.Equal(2, (double)total / draws, 4 * Math.Sqrt(4.0 / draws));
    }

    [Fact]
    public void InfeasibleMomentPairsAndInvalidCountsAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>("rateMean", () => CountMoments.MixedPoisson(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>("rateVariance", () => CountMoments.MixedPoisson(0, 1));
        Assert.Throws<ArgumentOutOfRangeException>("rateVariance", () => CountMoments.MixedPoisson(1, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>("trials", () => CountMoments.MixedBinomial(-1, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>("probabilityMean", () => CountMoments.MixedBinomial(2, double.NaN, 0));
        Assert.Throws<ArgumentOutOfRangeException>("probabilityVariance", () => CountMoments.MixedBinomial(2, 0.5, 0.26));
        Assert.Throws<ArgumentOutOfRangeException>("concentrations", () =>
            CountMoments.DirichletMultinomialCovariance(2, [1, 0], 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>("second", () =>
            CountMoments.DirichletMultinomialCovariance(2, [1, 2], 0, 2));
        Assert.Throws<NumericsArgumentException>(() => CountMoments.PoissonDispersion([1, -1]));
        Assert.Throws<NumericsArgumentException>(() => CountMoments.PoissonDispersion([1]));
    }
}
