// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Numerics;

public sealed class RandomCountTests
{
    [Fact]
    public void EndpointsAreDeterministicAndDoNotAdvanceTheSource()
    {
        var rng = new Philox(313);
        Assert.Equal(0, rng.NextPoisson(0));
        Assert.Equal(0, rng.NextBinomial(0, 0.4));
        Assert.Equal(0, rng.NextBinomial(100, 0));
        Assert.Equal(int.MaxValue, rng.NextBinomial(int.MaxValue, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextBinomial(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextBinomial(1, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextBinomial(10, 1.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextPoisson(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextPoisson(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextPoisson(double.NaN));
        Assert.Equal(new Philox(313).NextUInt64(), rng.NextUInt64());
    }

    [Fact]
    public void AnInvalidParameterIsReportedWithItsValue()
    {
        var rng = new Philox(313);
        Assert.Equal(1.01, Assert.Throws<ArgumentOutOfRangeException>(
            "probability", () => rng.NextBinomial(10, 1.01)).ActualValue);
        Assert.Equal(-1.0, Assert.Throws<ArgumentOutOfRangeException>("mean", () => rng.NextPoisson(-1)).ActualValue);
    }

    [Fact]
    public void PoissonAtTheCountLimitChecksTheAcceptedDrawBeforeConversion()
    {
        // The high bits give the uniform pairs (0.5, 0.5) and (0.75, 0.5).
        // The first proposal is exactly the limit and the second exceeds it.
        const ulong half = 1UL << 63;
        const ulong threeQuarters = 3UL << 62;
        var rng = new ScriptedSource(half, half, threeQuarters, half);
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextPoisson(int.MaxValue + 1.0));
        Assert.Equal(int.MaxValue, rng.NextPoisson(int.MaxValue));
        Assert.Throws<OverflowException>(() => rng.NextPoisson(int.MaxValue));
    }

    private sealed class ScriptedSource(params ulong[] words) : RandomSource
    {
        private int _index;
        public override ulong NextUInt64() => words[_index++];
    }

    [Theory]
    [InlineData(0, 0.1)]
    [InlineData(0, 9.99)]
    [InlineData(0, 10)]
    [InlineData(0, 1e9)]
    [InlineData(1, 0.4)]
    [InlineData(10, 0.9)]
    [InlineData(20, 0.5)]
    [InlineData(500, 0.96)]
    [InlineData(int.MaxValue, 1e-9)]
    [InlineData(int.MaxValue, 0.35)]
    public void MomentsAgreeWithTheSamplingLaws(int trials, double parameter)
    {
        var rng = new Philox(5124);
        var mean = trials == 0 ? parameter : trials * parameter;
        var variance = trials == 0 ? mean : mean * (1 - parameter);
        var fourth = 3 * variance * variance + variance * (trials == 0 ? 1 : 1 - 6 * parameter * (1 - parameter));
        const int draws = 50000;
        var sum = 0.0;
        var squares = 0.0;
        for (var i = 0; i < draws; i++)
        {
            var k = trials == 0 ? rng.NextPoisson(parameter) : rng.NextBinomial(trials, parameter);
            Assert.InRange(k, 0, trials == 0 ? int.MaxValue : trials);
            var delta = k - mean;
            sum += delta;
            squares += delta * delta;
        }

        Assert.InRange(Math.Abs(sum / draws), 0, 5 * Math.Sqrt(variance / draws));
        Assert.InRange(Math.Abs(squares / draws - variance), 0, 5 * Math.Sqrt((fourth - variance * variance) / draws));
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void PoissonDrawsFitTheExactProbabilities()
    {
        // A small error in the acceptance rule changes the shape and leaves the mean and variance within their limits.
        // With 200,000 draws this test misses a rule without Stirling's correction. With this many it does not.
        const int draws = 4_000_000;
        const double mean = 10;
        var observed = new double[25];
        var expected = new double[observed.Length];
        var probability = Math.Exp(-mean);
        for (var k = 0; k < expected.Length - 1; k++)
        {
            expected[k] = draws * probability;
            probability *= mean / (k + 1);
        }

        expected[^1] = draws - expected.Sum();
        var rng = new Philox(5124);
        for (var i = 0; i < draws; i++)
        {
            observed[Math.Min(rng.NextPoisson(mean), observed.Length - 1)]++;
        }

        Assert.InRange(ChiSquaredTest.GoodnessOfFit<double>(observed, expected).PValue, 0.001, 1);
    }

    [Fact]
    public void BinomialDrawsFitTheExactProbabilities()
    {
        // This finds a wrong constant in the sampler that leaves the mean and variance within their limits. With 20
        // trials it would not. The two end cells take the tails, so that each cell expects more than 30 draws.
        const int draws = 500_000;
        const int trials = 1000;
        const int lowest = 445;
        const int highest = 555;
        var observed = new double[highest - lowest + 1];
        var expected = new double[observed.Length];
        var probability = Math.ScaleB(1, -trials);
        for (var k = 0; k <= trials; k++)
        {
            expected[Cell(k)] += draws * probability;
            probability *= (double)(trials - k) / (k + 1);
        }

        var rng = new Philox(5124);
        for (var i = 0; i < draws; i++)
        {
            observed[Cell(rng.NextBinomial(trials, 0.5))]++;
        }

        Assert.InRange(ChiSquaredTest.GoodnessOfFit<double>(observed, expected).PValue, 0.001, 1);

        static int Cell(int k) => Math.Clamp(k, lowest, highest) - lowest;
    }
}
