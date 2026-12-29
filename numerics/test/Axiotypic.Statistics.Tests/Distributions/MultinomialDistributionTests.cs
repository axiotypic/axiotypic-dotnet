// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

public sealed class MultinomialDistributionTests
{
    [Fact]
    public void EveryMassAndMomentAgreesWithFourIndependentDraws()
    {
        // Enumerate the 256 equally likely sequences of four tickets. Two tickets have label 1.
        var frequencies = new int[25];
        for (var sequence = 0; sequence < 256; sequence++)
        {
            int a = 0, b = 0;
            for (var shift = 0; shift < 8; shift += 2)
            {
                var ticket = (sequence >> shift) & 3;
                if (ticket == 0)
                    a++;
                else if (ticket < 3)
                    b++;
            }

            frequencies[5 * a + b]++;
        }

        var law = new MultinomialDistribution(4, [0.25, 0.5, 0.25]);
        double mass = 0, mean = 0, square = 0, product = 0;
        for (var a = 0; a <= 4; a++)
        {
            for (var b = 0; b <= 4 - a; b++)
            {
                int[] counts = [a, b, 4 - a - b];
                var expected = frequencies[5 * a + b] / 256.0;
                Assert.Equal(expected, law.Probability(counts), 1e-12);
                Assert.Equal(Math.Log(expected), law.LogProbability(counts), 1e-12);
                mass += law.Probability(counts);
                mean += expected * a;
                square += expected * a * a;
                product += expected * a * b;
            }
        }

        Assert.Equal(1, mass, 1e-12);
        Assert.Equal(mean, law.Mean(0));
        Assert.Equal(square - mean * mean, law.Covariance(0, 0));
        Assert.Equal(product - mean * law.Mean(1), law.Covariance(0, 1));
        Assert.Equal(law.Covariance(0, 1), law.Covariance(1, 0));
        Assert.Equal(0, law.Covariance(0, 0) + law.Covariance(0, 1) + law.Covariance(0, 2));
    }

    [Fact]
    public void C01SyntheticJointLawFactorsByEitherMargin()
    {
        // Three rows and three columns in row-major order. The bottom right cell is impossible.
        var table = MultinomialDistribution.FromWeights(1, [12, 16, 2, 23, 29, 8, 5, 5, 0]);
        double[] rows = [0.3, 0.6, 0.1], columns = [0.4, 0.5, 0.1];
        for (var i = 0; i < 3; i++)
        {
            int[] row = [3 * i, 3 * i + 1, 3 * i + 2];
            int[] column = [i, i + 3, i + 6];
            Assert.Equal(rows[i], table.Marginal(row).Mean, 1e-12);
            Assert.Equal(columns[i], table.Marginal(column).Mean, 1e-12);
            var givenRow = table.Conditional(1, row);
            var givenColumn = table.Conditional(1, column);
            for (var j = 0; j < 3; j++)
            {
                Assert.Equal(table.Mean(row[j]), rows[i] * givenRow.Mean(j), 1e-12);
                Assert.Equal(table.Mean(column[j]), columns[i] * givenColumn.Mean(j), 1e-12);
            }
        }

        var first = table.Conditional(1, [0, 3, 6]).Mean(0);
        Assert.Equal(0.12 / 0.4, first, 1e-12);
        var odds = first / (1 - first);
        Assert.Equal(3.0 / 7, odds, 1e-12);
        Assert.Equal(first, odds / (1 + odds), 1e-12);
        Assert.Equal(first, MultinomialDistribution.FromWeights(1, [odds, 1]).Mean(0), 1e-12);
        Assert.Throws<ArgumentException>("categories", () => table.Conditional(1, [8]));
    }

    [Fact]
    public void C01MarginalIndependenceCanDisappearAfterConditioning()
    {
        var law = MultinomialDistribution.FromWeights(1, [3, 1, 1, 3, 1, 3, 3, 1]);
        Assert.Equal(0.25, law.Marginal([0, 1]).Mean);
        Assert.Equal(0.5, law.Marginal([0, 1, 2, 3]).Mean);
        Assert.Equal(0.5, law.Marginal([0, 1, 4, 5]).Mean);
        for (var c = 0; c < 2; c++)
        {
            int[] group = [c, c + 2, c + 4, c + 6];
            var given = law.Conditional(1, group);
            Assert.Equal(c == 0 ? 0.375 : 0.125, given.Mean(0), 1e-12);
            Assert.Equal(0.25, given.Marginal([0, 1]).Mean * given.Marginal([0, 2]).Mean, 1e-12);
            for (var i = 0; i < group.Length; i++)
                Assert.Equal(law.Mean(group[i]), law.Marginal(group).Mean * given.Mean(i), 1e-12);
        }
    }

    [Fact]
    public void C02ConditioningIndependentPoissonCountsGivesABinomial()
    {
        var law = MultinomialDistribution.FromWeights(7, [2, 3]);
        var total = new PoissonDistribution(5).Probability(7);
        for (var i = 0; i <= 7; i++)
        {
            var joint = new PoissonDistribution(2).Probability(i) * new PoissonDistribution(3).Probability(7 - i);
            Assert.Equal(joint / total, law.Probability([i, 7 - i]), 1e-12);
            Assert.Equal(joint / total, law.Marginal(0).Probability(i), 1e-12);
        }

        Assert.Equal(0.290304, law.Probability([3, 4]), 1e-12);
        var all = new MultinomialDistribution(50, [0.04, 0.12, 0.84]);
        Assert.Equal(2, all.Mean(0), 1e-12);
        Assert.Equal(6, all.Mean(1), 1e-12);
        Assert.Equal(1.92, all.Covariance(0, 0), 1e-12);
        Assert.Equal(5.28, all.Covariance(1, 1), 1e-12);
        Assert.Equal(-0.24, all.Covariance(0, 1), 1e-12);
        var pair = all.Conditional(8, [1, 0]);
        Assert.Equal(6, pair.Mean(0), 1e-12);
        Assert.Equal(1.5, pair.Covariance(1, 1), 1e-12);
        Assert.Equal(-1.5, pair.Covariance(0, 1), 1e-12);
    }

    [Fact]
    public void NormalizationKeepsSmallCategoriesAndCopiesTheInput()
    {
        double[] weights = [double.MaxValue, 0, double.MaxValue];
        var law = MultinomialDistribution.FromWeights(3, weights);
        weights[0] = 0;
        Assert.Equal([0.5, 0, 0.5], law.Probabilities.ToArray());
        Assert.Equal(0.375, law.Probability([1, 0, 2]), 1e-12);
        Assert.Equal(0, law.Probability([1, 1, 1]));
        Assert.Equal(double.NegativeInfinity, law.LogProbability([1, 1, 1]));
        Assert.Equal(double.NegativeInfinity, law.LogProbability([-1, 0, 4]));
        Assert.Equal(double.NegativeInfinity, law.LogProbability([int.MaxValue, 0, int.MaxValue]));
        Assert.Equal(0, law.Probability([1, 0, 1]));
        Assert.Equal(1, law.Marginal([2, 0]).SuccessProbability);
        Assert.Throws<ArgumentException>("counts", () => law.LogProbability([1, 2]));
        Assert.Throws<ArgumentException>("subtotal", () => law.Conditional(2, [2, 0]));
        Assert.Throws<ArgumentException>("categories", () => law.Marginal([0, 0]));
        Assert.Throws<ArgumentOutOfRangeException>("categories", () => law.Conditional(1, [4]));
        Assert.Throws<ArgumentOutOfRangeException>("subtotal", () => law.Conditional(4, [1]));
    }

    [Fact]
    public void RareEventsAndLargeCentralCountsKeepFiniteLogMass()
    {
        var rare = new MultinomialDistribution(2, [1, double.Epsilon]);
        Assert.Equal(0, rare.Probability([0, 2]));
        Assert.Equal(2 * Math.Log(double.Epsilon), rare.LogProbability([0, 2]), 1e-12);
        Assert.Equal(2 * double.Epsilon, rare.Covariance(0, 0));
        var large = new MultinomialDistribution(2_000_000_000, [0.5, 0.25, 0.25]);
        // Two central binomial probabilities at 2n and n. Use the first Stirling correction.
        const double n = 1e9;
        var log = -0.5 * (Math.Log(Math.PI * n) + Math.Log(Math.PI * n / 2)) - 3 / (8 * n);
        Assert.Equal(log, large.LogProbability([1_000_000_000, 500_000_000, 500_000_000]), 1e-10);
    }

    [Fact]
    public void DegenerateLawsConsumeNoRandomWords()
    {
        var rng = new Philox(123);
        var point = new MultinomialDistribution(int.MaxValue, [0, 1, 0]);
        Assert.Equal([0, int.MaxValue, 0], point.Sample(rng));
        Assert.Equal(0, point.LogProbability([0, int.MaxValue, 0]));
        var zero = new MultinomialDistribution(0, [0.25, 0.75]);
        Assert.Equal(1, zero.Probability([0, 0]));
        Assert.Equal([0, 0], zero.Sample(rng));
        Assert.Equal([7], new MultinomialDistribution(7, [1]).Sample(rng));
        Assert.Equal(new Philox(123).NextUInt64(), rng.NextUInt64());
    }

    [Fact]
    public void InvalidLawsAreRefusedBeforeUse()
    {
        Assert.Throws<ArgumentOutOfRangeException>("trials", () => new MultinomialDistribution(-1, [1]));
        Assert.Throws<ArgumentOutOfRangeException>("probabilities", () => new MultinomialDistribution(1, []));
        Assert.Throws<ArgumentException>("probabilities", () => new MultinomialDistribution(1, [0.3, 0.6]));
        Assert.Throws<ArgumentException>("weights", () => MultinomialDistribution.FromWeights(0, [0, 0]));
        Assert.Throws<ArgumentOutOfRangeException>("weights", () =>
            MultinomialDistribution.FromWeights(1, [double.Epsilon, double.MaxValue]));
        foreach (var invalid in new[] { -1, double.NaN, double.PositiveInfinity })
            Assert.Throws<ArgumentOutOfRangeException>("probabilities", () => new MultinomialDistribution(1, [1, invalid]));
    }
}
