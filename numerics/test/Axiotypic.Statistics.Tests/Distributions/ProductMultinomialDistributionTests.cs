// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

public sealed class ProductMultinomialDistributionTests
{
    [Fact]
    public void TwoUnequalGroupsNormalizeOnTheirOwnSupport()
    {
        var a = new MultinomialDistribution(2, [0.25, 0.75]);
        var b = new MultinomialDistribution(1, [0.5, 0, 0.5]);
        MultinomialDistribution[] input = [a, b];
        var law = new ProductMultinomialDistribution(input);
        input[0] = b;
        Assert.Same(a, law.Groups[0]);
        Assert.Equal(5, law.CategoryCount);
        Assert.Equal([0, 2], law.GroupStarts.ToArray());
        double[] weights = [9, 6, 1];
        double mass = 0, cross = 0;
        for (var i = 0; i <= 2; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                int[] counts = [i, 2 - i, 0, 0, 0];
                counts[2 + j] = 1;
                var expected = j == 1 ? 0 : weights[i] / 32;
                var actual = law.Probability(counts);
                Assert.Equal(expected, actual, 1e-12);
                if (expected == 0)
                    Assert.Equal(double.NegativeInfinity, law.LogProbability(counts));
                else
                    Assert.Equal(Math.Log(expected), law.LogProbability(counts), 1e-12);
                mass += actual;
                cross += actual * i * counts[2];
            }
        }

        Assert.Equal(1, mass, 1e-12);
        Assert.Equal(law.Mean(0) * law.Mean(2), cross, 1e-12);
        Assert.Equal(0, law.Covariance(0, 2));
        Assert.Equal(-0.25, law.Covariance(2, 4));
        Assert.Equal(0, law.Probability([1, 0, 1, 0, 1])); // Right grand total, wrong group totals.
        Assert.Throws<ArgumentException>("counts", () => law.Probability([1, 2]));
        Assert.Throws<ArgumentOutOfRangeException>("second", () => law.Covariance(1, 5));
        Assert.Throws<ArgumentOutOfRangeException>("groups", () => new ProductMultinomialDistribution());
        Assert.Throws<ArgumentNullException>("groups", () => new ProductMultinomialDistribution(a, null!));
    }

    [Fact]
    public void C02FixingThirtyAndTwentyRemovesTheCrossGroupCovariance()
    {
        var a = MultinomialDistribution.FromWeights(30, [2, 28]);
        var b = MultinomialDistribution.FromWeights(20, [6, 14]);
        var law = new ProductMultinomialDistribution(a, b);
        Assert.Equal(2, law.Mean(0), 1e-12);
        Assert.Equal(6, law.Mean(2), 1e-12);
        Assert.Equal(0, law.Covariance(0, 2));
        Assert.Equal(2 * 28.0 / 30, law.Covariance(0, 0), 1e-12);
        Assert.Equal(6 * 14.0 / 20, law.Marginal(2).Variance, 1e-12);
        Assert.Equal(law.Covariance(0, 0), -law.Covariance(0, 1), 1e-12);
    }

    [Fact]
    public void IndexedGroupsReplayInAnyOrderIncludingAnEmptyGroup()
    {
        var first = new MultinomialDistribution(30, [0.1, 0.5, 0.4]);
        var last = new MultinomialDistribution(20, [0, 0.75, 0.25]);
        var law = new ProductMultinomialDistribution(first, new MultinomialDistribution(0, [1]), last);
        Assert.Equal(514, (int)RandomStreamOperation.NumericsMultinomial);
        var draw = law.SampleByGroup(42, run: 5, firstJob: 16);
        var key = ((UInt128)514 << 96) | ((UInt128)5 << 64) | 42;
        Assert.Equal(last.Sample(new Philox(key, 18)), draw[4..]);
        Assert.Equal(0, draw[3]);
        Assert.Equal(first.Sample(new Philox(key, 16)), draw[..3]);
        Assert.Equal(draw, law.SampleByGroup(42, run: 5, firstJob: 16));
        Assert.Throws<ArgumentOutOfRangeException>(() => law.SampleByGroup(42, firstJob: uint.MaxValue));

        var sequential = new Philox(88);
        var expected = new Philox(88);
        var counts = law.Sample(sequential);
        Assert.Equal(first.Sample(expected), counts[..3]);
        Assert.Equal(last.Sample(expected), counts[4..]);
        Assert.Equal(expected.NextUInt64(), sequential.NextUInt64());
        Assert.Throws<ArgumentException>("destination", () => law.Sample(new int[2], sequential));
    }

    [Fact]
    public void EveryDrawKeepsBothTotalsAndTheMeansMatchWithinFourStandardErrors()
    {
        const int draws = 16384;
        var first = new MultinomialDistribution(30, [0.2, 0.3, 0.5]);
        var last = new MultinomialDistribution(20, [0.2, 0.8]);
        var law = new ProductMultinomialDistribution(first, last);
        var rng = PhiloxStreams.Create(314159, RandomStreamOperation.NumericsMultinomial, run: 17);
        var totals = new double[law.CategoryCount];
        Span<int> counts = stackalloc int[5];
        for (var i = 0; i < draws; i++)
        {
            law.Sample(counts, rng);
            Assert.Equal(30, counts[0] + counts[1] + counts[2]);
            Assert.Equal(20, counts[3] + counts[4]);
            for (var j = 0; j < counts.Length; j++)
                totals[j] += counts[j];
        }

        for (var i = 0; i < totals.Length; i++)
            Assert.Equal(law.Mean(i), totals[i] / draws, 4 * Math.Sqrt(law.Covariance(i, i) / draws));
    }
}
