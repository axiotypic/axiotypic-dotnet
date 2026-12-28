// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

/// <summary>Checks the triangular distribution against hand calculations and at the ends of its range.</summary>
public sealed class TriangularDistributionTests
{
    private static readonly TriangularDistribution[] s_all =
    [
        new(0, 1, 2),
        new(80, 100, 150),
        new(0, 0, 1),
        new(0, 1, 1),
        new(-1, 0, 0),
        new(-3, 1, 2),
        new(0, 0.1, 0.3),
        new(1e9, 1e9 + 0.25, 1e9 + 1),
        new(-1e15 - 3, -1e15 - 1, -1e15),
        new(1, Math.BitIncrement(1.0), 1 + 1e-15),
        new(1, 1, Math.BitIncrement(1.0)),
        new(0, 1e-300, 1e300),
        new(-double.MaxValue, 0, double.MaxValue),
        new(-double.MaxValue, double.MaxValue, double.MaxValue),
        new(0, 0, double.Epsilon),
        new(-1e-310, 2e-310, 3e-310),
    ];

    private static readonly double[] s_probabilities =
    [
        0, double.Epsilon, 1e-310, 1e-300, 1e-100, 1e-16, 1e-5, 0.02, 0.1, 0.25, 0.3, 1.0 / 3.0, 0.4, 0.49, 0.5, 0.51,
        0.6, 0.7, 0.75, 0.9, 0.999, 1 - 1e-12, 1 - 1.2e-16, 1,
    ];

    [Fact]
    public void Values_MatchAHandCalculation()
    {
        // The whole area is a half times 4 times the peak, so the peak is a half. A quarter of it is below the mode.
        var distribution = new TriangularDistribution(low: 0, mode: 1, high: 4);

        Assert.Equal((0.0, 1.0, 4.0), (distribution.Low, distribution.Mode, distribution.High));
        Assert.Equal(0.5, distribution.Density(1));
        Assert.Equal(0.25, distribution.Density(0.5));
        Assert.Equal(0.25, distribution.Density(2.5));
        Assert.Equal(0.25, distribution.CumulativeProbability(1));
        Assert.Equal(0.0625, distribution.CumulativeProbability(0.5));
        Assert.Equal(0.8125, distribution.CumulativeProbability(2.5), 1e-15);
        Assert.Equal(0.1875, distribution.UpperProbability(2.5), 1e-16);
        Assert.Equal(1.0, distribution.Quantile(0.25));
        Assert.Equal(0.5, distribution.Quantile(0.0625));
        Assert.Equal(2.5, distribution.Quantile(0.8125), 1e-15);
        Assert.Equal(2.5, distribution.UpperQuantile(0.1875), 1e-15);

        // (0 + 1 + 4) / 3, and (0 + 1 + 16 - 0 - 0 - 4) / 18.
        Assert.Equal(5.0 / 3.0, distribution.Mean, 1e-15);
        Assert.Equal(13.0 / 18.0, distribution.Variance, 1e-15);
        Assert.Equal(Math.Sqrt(13.0 / 18.0), distribution.StandardDeviation, 1e-15);
    }

    [Fact]
    public void ModeAtAnEnd_HasItsPeakThere()
    {
        var falling = new TriangularDistribution(2, 2, 6);
        var rising = new TriangularDistribution(2, 6, 6);

        Assert.Equal((0.5, 0.25, 0.0), (falling.Density(2), falling.Density(4), falling.Density(6)));
        Assert.Equal((0.0, 0.25, 0.5), (rising.Density(2), rising.Density(4), rising.Density(6)));
        Assert.Equal((Math.Log(0.5), double.NegativeInfinity), (falling.LogDensity(2), falling.LogDensity(6)));
        Assert.Equal((double.NegativeInfinity, Math.Log(0.5)), (rising.LogDensity(2), rising.LogDensity(6)));
        Assert.Equal((0.75, 0.25), (falling.CumulativeProbability(4), falling.UpperProbability(4)));
        Assert.Equal((0.25, 0.75), (rising.CumulativeProbability(4), rising.UpperProbability(4)));
        Assert.Equal((0.0, 1.0), (falling.CumulativeProbability(2), falling.UpperProbability(2)));
        Assert.Equal((1.0, 0.0), (rising.CumulativeProbability(6), rising.UpperProbability(6)));
    }

    [Fact]
    public void OutsideItsEnds_NothingIsLikely()
    {
        foreach (var distribution in s_all)
        {
            foreach (var x in new[] { double.NegativeInfinity, Math.BitDecrement(distribution.Low) })
            {
                Assert.Equal(0.0, distribution.Density(x));
                Assert.Equal(double.NegativeInfinity, distribution.LogDensity(x));
                Assert.Equal(0.0, distribution.CumulativeProbability(x));
                Assert.Equal(1.0, distribution.UpperProbability(x));
            }

            foreach (var x in new[] { double.PositiveInfinity, Math.BitIncrement(distribution.High) })
            {
                Assert.Equal(0.0, distribution.Density(x));
                Assert.Equal(double.NegativeInfinity, distribution.LogDensity(x));
                Assert.Equal(1.0, distribution.CumulativeProbability(x));
                Assert.Equal(0.0, distribution.UpperProbability(x));
            }

            Assert.Equal(distribution.Low, distribution.Quantile(0));
            Assert.Equal(distribution.Low, distribution.UpperQuantile(1));
            Assert.Equal(distribution.High, distribution.Quantile(1));
            Assert.Equal(distribution.High, distribution.UpperQuantile(0));
        }
    }

    [Fact]
    public void Quantiles_RiseStayInsideTheEndsAndGiveBackTheirProbability()
    {
        foreach (var distribution in s_all)
        {
            var name = GetName(distribution);
            var last = distribution.Low;

            foreach (var probability in s_probabilities)
            {
                var lower = distribution.Quantile(probability);
                Assert.True(lower >= last && lower <= distribution.High, $"{name}: {lower:R} follows {last:R}.");
                last = lower;

                AssertGivesBack(probability, lower, distribution.CumulativeProbability);
                AssertGivesBack(
                    probability, distribution.UpperQuantile(probability), distribution.UpperProbability);
            }

            void AssertGivesBack(double probability, double value, Func<double, double> getTail)
            {
                // The probability changes by a relative 2e-15, or by less than rounding the quantile changes it.
                var before = getTail(Math.BitDecrement(value));
                var after = getTail(Math.BitIncrement(value));
                var allowed = (2e-15 * probability) + double.Epsilon;

                Assert.True(
                    probability >= Math.Min(before, after) - allowed
                        && probability <= Math.Max(before, after) + allowed,
                    $"{name}: the probability at {value:R} is {getTail(value):R} and not {probability:R}.");
            }
        }
    }

    [Fact]
    public void ASubnormalWidth_RoundsOnlyTheFinalQuantile()
    {
        // The falling triangle has quantile width × (1 - √(1 - p)). At p = 3/8 this is about
        // 0.419 times the smallest positive double. At p = 1/2 it is about 0.586 times that value.
        var falling = new TriangularDistribution(0, 0, 2 * double.Epsilon);
        var rising = new TriangularDistribution(-2 * double.Epsilon, 0, 0);

        Assert.Equal(0.0, falling.Quantile(0.375));
        Assert.Equal(0.0, rising.UpperQuantile(0.375));
        Assert.Equal(double.Epsilon, falling.Quantile(0.5));
        Assert.Equal(-double.Epsilon, rising.UpperQuantile(0.5));
    }

    [Fact]
    public void Quantiles_NearAnEndAtZero_KeepTheirDigits()
    {
        // Here the quantile is p / 2 with a relative error of p / 4, which 1 minus a square root would lose.
        var falling = new TriangularDistribution(0, 0, 1);
        var rising = new TriangularDistribution(-1, 0, 0);

        foreach (var probability in new[] { 1e-300, 1e-100, 1e-20 })
        {
            Assert.Equal(0.5 * probability, falling.Quantile(probability), 1e-15 * probability);
            Assert.Equal(-0.5 * probability, rising.UpperQuantile(probability), 1e-15 * probability);
            Assert.Equal(2.0 * probability, falling.CumulativeProbability(probability), 1e-15 * probability);
            Assert.Equal(2.0 * probability, rising.UpperProbability(-probability), 1e-15 * probability);
        }
    }

    [Fact]
    public void Quantiles_AtTheMode_AreExactAndNearItDoNotPassIt()
    {
        for (var mode = 1; mode <= 1000; mode++)
        {
            var symmetric = new TriangularDistribution(0, mode, 2.0 * mode);

            Assert.Equal(mode, symmetric.Quantile(0.5));
            Assert.Equal(mode, symmetric.UpperQuantile(0.5));
            Assert.True(symmetric.Quantile(Math.BitDecrement(0.5)) <= mode, $"{mode}, lower");
            Assert.True(symmetric.UpperQuantile(Math.BitDecrement(0.5)) >= mode, $"{mode}, upper");
        }
    }

    [Fact]
    public void Tails_AddUpToOneAndNeverCross()
    {
        foreach (var distribution in s_all)
        {
            var name = GetName(distribution);
            var (lastLower, lastUpper) = (0.0, 1.0);
            var arguments = s_probabilities.Select(distribution.Quantile)
                .SelectMany(x => new[] { Math.BitDecrement(x), x, Math.BitIncrement(x) })
                .Order();

            foreach (var x in arguments)
            {
                var (lower, upper) = (distribution.CumulativeProbability(x), distribution.UpperProbability(x));

                Assert.True(lower is >= 0.0 and <= 1.0 && upper is >= 0.0 and <= 1.0, $"{name} at {x:R}");
                Assert.True(Math.Abs(lower + upper - 1.0) <= 1e-15, $"{name} at {x:R}: {lower + upper:R}");
                Assert.True(distribution.Density(x) >= 0.0, $"{name} at {x:R}");

                // Rounding may reverse neighbors in the last digits.
                Assert.True(lower >= lastLower - 1e-15 && upper <= lastUpper + 1e-15, $"{name} at {x:R}");
                (lastLower, lastUpper) = (lower, upper);
            }
        }
    }

    [Fact]
    public void MirrorImages_AreEqual()
    {
        foreach (var distribution in s_all)
        {
            var mirror = new TriangularDistribution(-distribution.High, -distribution.Mode, -distribution.Low);
            Assert.Equal(-distribution.Mean, mirror.Mean);
            Assert.Equal(distribution.Variance, mirror.Variance);
            Assert.Equal(distribution.StandardDeviation, mirror.StandardDeviation);

            foreach (var probability in s_probabilities)
            {
                var x = distribution.Quantile(probability);
                Assert.Equal(-x, mirror.UpperQuantile(probability));
                Assert.Equal(distribution.Density(x), mirror.Density(-x));

                // At the mode, each distribution measures from its own low value, so the last digit can differ.
                var (lower, upper) = (distribution.CumulativeProbability(x), distribution.UpperProbability(x));
                Assert.Equal(lower, mirror.UpperProbability(-x), 1e-15 * lower);
                Assert.Equal(upper, mirror.CumulativeProbability(-x), 1e-15 * upper);
            }
        }
    }

    [Fact]
    public void AWidthThatDoesNotFitInADouble_GivesFiniteResults()
    {
        var distribution = new TriangularDistribution(-double.MaxValue, 0, double.MaxValue);

        Assert.Equal(0.0, distribution.Mean);
        Assert.Equal(double.PositiveInfinity, distribution.Variance);

        // The width over the square root of 24.
        Assert.Equal(double.MaxValue / Math.Sqrt(6), distribution.StandardDeviation, 1e293);
        Assert.Equal(1.0 / double.MaxValue, distribution.Density(0), 1e-323);
        Assert.Equal(0.125, distribution.CumulativeProbability(-0.5 * double.MaxValue), 1e-16);
        Assert.Equal(-0.5 * double.MaxValue, distribution.Quantile(0.125), 1e293);
        Assert.Equal(0.5 * double.MaxValue, distribution.UpperQuantile(0.125), 1e293);
    }

    [Fact]
    public void AMeanNearZero_KeepsItsDigits()
    {
        // The three doubles add up to the distance of the last from 67, and to 2⁻⁵⁰.
        Assert.Equal((67.00000001 - 67) / 3, new TriangularDistribution(-100, 33, 67.00000001).Mean);
        Assert.Equal(Math.ScaleB(1, -50) / 3, new TriangularDistribution(-1, Math.ScaleB(1, -50), 1).Mean);

        // Adding the low and the high value rounds, by as much as the whole sum of the three.
        var belowHalf = Math.BitDecrement(0.5);
        Assert.Equal(-Math.ScaleB(1, -53) / 3, new TriangularDistribution(-1, belowHalf, belowHalf).Mean);
        Assert.Equal(double.Epsilon, new TriangularDistribution(-double.MaxValue, 2 * double.Epsilon, double.MaxValue).Mean);

        // These are too large to add.
        Assert.Equal(double.MaxValue, new TriangularDistribution(
            Math.BitDecrement(double.MaxValue), double.MaxValue, double.MaxValue).Mean);
        Assert.Equal(
            -1e300 / 3, new TriangularDistribution(-double.MaxValue, -1e300, double.MaxValue).Mean, 1e285);
    }

    [Fact]
    public void ADensityNearAnEnd_KeepsItsDigits()
    {
        // The value over the mode is about 1e-313, which has only 11 digits. The density is 2x / (mode high).
        const double Expected = 3.2937709722749772e-304;
        var distribution = new TriangularDistribution(0, 3e-10, 7e-10);
        Assert.Equal(Expected, distribution.Density(7 * double.Epsilon), 1e-15 * Expected);
    }

    [Fact]
    public void NaN_GivesNaN()
    {
        var distribution = new TriangularDistribution(0, 1, 4);

        Assert.Equal(double.NaN, distribution.Density(double.NaN));
        Assert.Equal(double.NaN, distribution.LogDensity(double.NaN));
        Assert.Equal(double.NaN, distribution.CumulativeProbability(double.NaN));
        Assert.Equal(double.NaN, distribution.UpperProbability(double.NaN));
        Assert.Equal(double.NaN, distribution.Quantile(double.NaN));
        Assert.Equal(double.NaN, distribution.UpperQuantile(double.NaN));
    }

    [Theory]
    [InlineData(double.NaN, 1, 2, "low")]
    [InlineData(double.NegativeInfinity, 1, 2, "low")]
    [InlineData(0, double.NaN, 2, "mode")]
    [InlineData(0, double.PositiveInfinity, 2, "mode")]
    [InlineData(0, 1, double.NaN, "high")]
    [InlineData(0, 1, double.PositiveInfinity, "high")]
    [InlineData(1, 1, 1, "high")]
    [InlineData(2, 1, 0, "high")]
    [InlineData(0, -0.1, 2, "mode")]
    [InlineData(0, 2.1, 2, "mode")]
    public void ImpossibleParameters_AreNamed(double low, double mode, double high, string parameter)
    {
        Assert.Equal(
            parameter,
            Assert.Throws<ArgumentOutOfRangeException>(() => new TriangularDistribution(low, mode, high)).ParamName);
    }

    [Fact]
    public void Draws_AreTheQuantilesOfUniformDraws()
    {
        var distribution = new TriangularDistribution(80, 100, 150);
        var uniforms = new Pcg64Dxsm(238);
        var rng = new Pcg64Dxsm(238);
        var draws = distribution.Sample(20_000, rng);

        Assert.All(draws, draw => Assert.Equal(distribution.Quantile(uniforms.NextOpenDouble()), draw));
        Assert.Equal(uniforms.NextUInt64(), rng.NextUInt64());
        Assert.All(draws, draw => Assert.InRange(draw, 80.0, 150.0));

        // The mean is 110. Five standard errors are 0.52.
        Assert.Equal(110.0, Stats.Mean(draws), 5 * distribution.StandardDeviation / Math.Sqrt(draws.Length));
    }

    [Fact]
    public void Calls_AllocateNothing()
    {
        var distribution = new TriangularDistribution(80, 100, 150);
        var rng = new Pcg64Dxsm(238);
        var draws = new double[16];
        Run();

        var before = AllocationCounter.Start();
        var sum = Run();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.True(double.IsFinite(sum));

        double Run()
        {
            distribution.Sample(draws, rng);
            return draws[0] + distribution.Density(90) + distribution.CumulativeProbability(90)
                + distribution.UpperProbability(120) + distribution.Quantile(0.1) + distribution.UpperQuantile(0.1)
                + distribution.Mean + distribution.Variance + distribution.StandardDeviation;
        }
    }

    private static string GetName(TriangularDistribution distribution)
    {
        return FormattableString.Invariant(
            $"Triangular({distribution.Low:R}, {distribution.Mode:R}, {distribution.High:R})");
    }
}
