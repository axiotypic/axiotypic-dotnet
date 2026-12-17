// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>Checks the distributions against each other, closed forms, and arguments at their limits.</summary>
public sealed class DistributionTests
{
    private static readonly double[] s_degrees = [0.01, 0.3, 1, 2, 3.7, 24, 119.9, 120, 5_000, 1e8, 1e12, 1e15];

    private static readonly double[] s_probabilities =
        [5e-324, 1e-310, 1e-300, 1e-100, 1e-16, 1e-5, 0.02, 0.1, 0.3, 0.49, 0.5, 0.51, 0.7, 0.9, 0.999, 1 - 1e-12];

    private static IEnumerable<(string Name, ContinuousDistribution Distribution)> All =>
    [
        ("Normal", NormalDistribution.Standard),
        ("Normal(100, 15)", new NormalDistribution(100, 15)),
        .. s_degrees.Select(d => ($"ChiSquared({d})", (ContinuousDistribution)new ChiSquaredDistribution(d))),
        .. s_degrees.Select(d => ($"StudentT({d})", (ContinuousDistribution)new StudentTDistribution(d))),
        .. s_degrees.SelectMany(
            d => s_degrees.Select(e => ($"F({d}, {e})", (ContinuousDistribution)new FDistribution(d, e)))),
    ];

    [Fact]
    public void Quantiles_RiseAndGiveBackTheirProbability()
    {
        foreach (var (name, distribution) in All)
        {
            var last = double.NegativeInfinity;

            foreach (var probability in s_probabilities)
            {
                var lower = distribution.Quantile(probability);
                var upper = distribution.UpperQuantile(probability);

                Assert.True(lower >= last, $"{name} at {probability:R}: {lower:R} follows {last:R}.");
                last = lower;

                AssertGivesBack(probability, lower, distribution.CumulativeProbability(lower), $"{name}, lower");
                AssertGivesBack(probability, upper, distribution.UpperProbability(upper), $"{name}, upper");
            }

            void AssertGivesBack(double probability, double value, double actual, string what)
            {
                // A subnormal probability has few digits, and the furthest quantiles do not fit in a double.
                if (value == 0.0 || double.IsInfinity(value) || probability < 1e-307)
                {
                    return;
                }

                // An error of 1e-15 in the quantile changes the probability by its density.
                var rounding = 1e-15 * Math.Abs(value) * distribution.Density(value);
                Assert.Equal(probability, actual, (1e-12 * probability) + rounding);
            }
        }
    }

    [Theory]
    [InlineData(61_308_567.26, 24.977, 1.6446e-300)]
    [InlineData(59, 14.127, 6.2898e-284)]
    [InlineData(3.7e12, 6.6359, 3.2523e-249)]
    public void UpperQuantile_WhereTheDensityUnderflows_GivesBackItsProbability(
        double d1, double d2, double probability)
    {
        var distribution = new FDistribution(d1, d2);
        var value = distribution.UpperQuantile(probability);

        Assert.True(distribution.Density(value) < 1e-307);
        AssertRelative(probability, distribution.UpperProbability(value), 1e-12);
    }

    [Fact]
    public void Tails_AddUpToOne_AndTheDensityIsNotNegative()
    {
        foreach (var (name, distribution) in All)
        {
            foreach (var x in new[] { -1e300, -3.0, -0.1, 0.0, 1e-300, 0.1, 0.9, 1.0, 1.1, 7.0, 1e5, 1e300 })
            {
                var sum = distribution.CumulativeProbability(x) + distribution.UpperProbability(x);

                Assert.True(Math.Abs(sum - 1.0) <= 1e-15, $"{name} at {x:R}: the tails add up to {sum:R}.");
                Assert.True(distribution.CumulativeProbability(x) is >= 0.0 and <= 1.0, $"{name} at {x:R}");
                Assert.True(distribution.Density(x) >= 0.0, $"{name} at {x:R}: density {distribution.Density(x)}.");
            }
        }
    }

    [Fact]
    public void ClosedForms_AreMatched()
    {
        var exponential = new ChiSquaredDistribution(2);
        var cauchy = new StudentTDistribution(1);
        var two = new StudentTDistribution(2);
        var ratio = new FDistribution(2, 2);

        foreach (var x in new[] { 1e-8, 0.1, 0.7, 1.0, 1.3, 4.0, 25.0, 300.0 })
        {
            AssertRelative(Math.Exp(-x / 2), exponential.UpperProbability(x));
            AssertRelative(Math.Exp(-x / 2) / 2, exponential.Density(x));
            AssertRelative(Math.Atan(1 / x) / Math.PI, cauchy.UpperProbability(x));
            AssertRelative(1 / (Math.PI * (1 + (x * x))), cauchy.Density(x));
            AssertRelative(1 / (2 + (x * x) + (x * Math.Sqrt(2 + (x * x)))), two.UpperProbability(x));
            AssertRelative(1 / (1 + x), ratio.UpperProbability(x));
            AssertRelative(x / (1 + x), ratio.CumulativeProbability(x));
            AssertRelative(1 / ((1 + x) * (1 + x)), ratio.Density(x));
        }
    }

    [Fact]
    public void RelatedDistributions_Agree()
    {
        foreach (var x in new[] { 1e-6, 0.2, 0.9, 1.0, 1.7, 3.0, 12.0 })
        {
            AssertRelative(
                2 * NormalDistribution.Standard.UpperProbability(x),
                new ChiSquaredDistribution(1).UpperProbability(x * x));

            foreach (var d in new[] { 0.5, 1.0, 4.0, 33.0, 2_500.0 })
            {
                // The square of t is F with one degree of freedom in the numerator.
                AssertRelative(
                    2 * new StudentTDistribution(d).UpperProbability(x),
                    new FDistribution(1, d).UpperProbability(x * x));

                foreach (var e in new[] { 0.5, 3.0, 80.0 })
                {
                    // The inverse of F swaps its degrees of freedom.
                    AssertRelative(
                        new FDistribution(d, e).UpperProbability(x),
                        new FDistribution(e, d).CumulativeProbability(1 / x));
                }
            }
        }
    }

    [Fact]
    public void Density_NearZero_DoesNotUnderflowOnTheWay()
    {
        // The density is a multiple of x, but is calculated from its square.
        AssertRelative(1e-200 / 4, new ChiSquaredDistribution(4).Density(1e-200), 5e-13);
        AssertRelative(6e-200, new FDistribution(4, 4).Density(1e-200), 5e-13);

        // The density is 1 / √(2πx).
        AssertRelative(1 / Math.Sqrt(2 * Math.PI * 1e-307), new ChiSquaredDistribution(1).Density(1e-307));
    }

    [Fact]
    public void ManyDegreesOfFreedom_ApproachTheLimit()
    {
        // At 1e15 degrees of freedom the tails still differ from the limit by a few parts in 1e13.
        const double Tolerance = 1e-12;

        foreach (var x in new[] { 0.3, 1.0, 2.5, 6.0 })
        {
            AssertRelative(
                NormalDistribution.Standard.UpperProbability(x),
                new StudentTDistribution(1e15).UpperProbability(x),
                Tolerance);

            foreach (var d in new[] { 0.3, 1.0, 5.0 })
            {
                AssertRelative(
                    new ChiSquaredDistribution(d).UpperProbability(x * d),
                    new FDistribution(d, 1e15).UpperProbability(x),
                    Tolerance);
            }
        }
    }

    [Fact]
    public void NormalDistribution_IsShiftedAndScaled()
    {
        var normal = new NormalDistribution(100, 15);

        Assert.Equal(NormalDistribution.Standard.UpperProbability(2), normal.UpperProbability(130));
        Assert.Equal(NormalDistribution.Standard.Density(-1) / 15, normal.Density(85), 1e-17);
        Assert.Equal(129.39945976810, normal.Quantile(0.975), 1e-10);
        Assert.Equal(0.5, normal.CumulativeProbability(100));
        Assert.Equal((100.0, 225.0, 15.0), (normal.Mean, normal.Variance, normal.StandardDeviation));
    }

    [Fact]
    public void SymmetricDistributions_AreMirrored()
    {
        foreach (var distribution in new ContinuousDistribution[]
        {
            NormalDistribution.Standard, new StudentTDistribution(0.4), new StudentTDistribution(17),
        })
        {
            Assert.Equal(0.0, distribution.Quantile(0.5));
            Assert.Equal(0.5, distribution.CumulativeProbability(0.0));

            foreach (var x in new[] { 1e-9, 0.4, 2.2, 30.0, 1e200 })
            {
                Assert.Equal(distribution.UpperProbability(x), distribution.CumulativeProbability(-x));
                Assert.Equal(distribution.Density(x), distribution.Density(-x));
            }

            foreach (var probability in new[] { 1e-200, 0.001, 0.3 })
            {
                Assert.Equal(distribution.UpperQuantile(probability), -distribution.Quantile(probability));
            }
        }
    }

    [Fact]
    public void StudentT_FarFromZero_DoesNotOverflow()
    {
        // The tail of one degree of freedom is 1 / (πx), although the square of these does not fit in a double.
        var cauchy = new StudentTDistribution(1);

        AssertRelative(1 / Math.PI / 1e200, cauchy.UpperProbability(1e200));
        AssertRelative(1 / Math.PI / 1e300, cauchy.CumulativeProbability(-1e300));
        AssertRelative(1e300 / Math.PI, cauchy.UpperQuantile(1e-300));
    }

    [Fact]
    public void MomentsThatDoNotExist_AreNaNOrInfinite()
    {
        Assert.Equal((7.0, 14.0), Moments(new ChiSquaredDistribution(7)));
        Assert.Equal((double.NaN, double.NaN), Moments(new StudentTDistribution(1)));
        Assert.Equal((0.0, double.PositiveInfinity), Moments(new StudentTDistribution(2)));
        Assert.Equal((0.0, 1.25), Moments(new StudentTDistribution(10)));
        Assert.Equal((double.NaN, double.NaN), Moments(new FDistribution(3, 2)));
        Assert.Equal((2.0, double.PositiveInfinity), Moments(new FDistribution(3, 4)));

        var (mean, variance) = Moments(new FDistribution(5, 10));
        Assert.Equal(1.25, mean);
        Assert.Equal(1.3541666666666667, variance, 1e-15);

        static (double Mean, double Variance) Moments(ContinuousDistribution distribution)
        {
            return (distribution.Mean, distribution.Variance);
        }
    }

    [Fact]
    public void Limits_AreExact()
    {
        foreach (var (name, distribution) in All)
        {
            var lowest = distribution is ChiSquaredDistribution or FDistribution ? 0.0 : double.NegativeInfinity;

            Assert.Equal(0.0, distribution.CumulativeProbability(double.NegativeInfinity));
            Assert.Equal(1.0, distribution.UpperProbability(double.NegativeInfinity));
            Assert.Equal(1.0, distribution.CumulativeProbability(double.PositiveInfinity));
            Assert.Equal(0.0, distribution.UpperProbability(double.PositiveInfinity));
            Assert.True(distribution.Density(double.NegativeInfinity) == 0.0, name);
            Assert.True(distribution.Density(double.PositiveInfinity) == 0.0, name);
            Assert.True(distribution.Quantile(0.0) == lowest, name);
            Assert.True(distribution.UpperQuantile(1.0) == lowest, name);
            Assert.Equal(double.PositiveInfinity, distribution.Quantile(1.0));
            Assert.Equal(double.PositiveInfinity, distribution.UpperQuantile(0.0));
        }
    }

    [Theory]
    [InlineData(1.0, double.PositiveInfinity)]
    [InlineData(2.0, 0.5)]
    [InlineData(3.0, 0.0)]
    public void DensityAtZero_DependsOnTheDegreesOfFreedom(double degreesOfFreedom, double expected)
    {
        Assert.Equal(expected, new ChiSquaredDistribution(degreesOfFreedom).Density(0.0));

        // F has the same shape there, but a density of one for two degrees of freedom.
        Assert.Equal(degreesOfFreedom == 2.0 ? 1.0 : expected, new FDistribution(degreesOfFreedom, 9).Density(0.0));
    }

    [Fact]
    public void NaN_GivesNaN()
    {
        foreach (var (_, distribution) in All)
        {
            Assert.Equal(double.NaN, distribution.Density(double.NaN));
            Assert.Equal(double.NaN, distribution.CumulativeProbability(double.NaN));
            Assert.Equal(double.NaN, distribution.UpperProbability(double.NaN));
            Assert.Equal(double.NaN, distribution.Quantile(double.NaN));
            Assert.Equal(double.NaN, distribution.UpperQuantile(double.NaN));
        }
    }

    [Theory]
    [InlineData(-1e-300)]
    [InlineData(1.0000000000000002)]
    [InlineData(double.PositiveInfinity)]
    public void Quantile_OfAnImpossibleProbability_Throws(double probability)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => NormalDistribution.Standard.Quantile(probability));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => NormalDistribution.Standard.UpperQuantile(probability));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(0.0099)]
    [InlineData(1.1e15)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NaN)]
    public void DegreesOfFreedom_OutOfRange_Throw(double value)
    {
        Assert.Equal(
            "degreesOfFreedom",
            Assert.Throws<ArgumentOutOfRangeException>(() => new ChiSquaredDistribution(value)).ParamName);
        Assert.Equal(
            "degreesOfFreedom",
            Assert.Throws<ArgumentOutOfRangeException>(() => new StudentTDistribution(value)).ParamName);
        Assert.Equal(
            "numeratorDegreesOfFreedom",
            Assert.Throws<ArgumentOutOfRangeException>(() => new FDistribution(value, 3)).ParamName);
        Assert.Equal(
            "denominatorDegreesOfFreedom",
            Assert.Throws<ArgumentOutOfRangeException>(() => new FDistribution(3, value)).ParamName);
    }

    [Theory]
    [InlineData(double.NaN, 1.0)]
    [InlineData(double.PositiveInfinity, 1.0)]
    [InlineData(0.0, 0.0)]
    [InlineData(0.0, -1.0)]
    [InlineData(0.0, double.NaN)]
    [InlineData(0.0, double.PositiveInfinity)]
    public void NormalParameters_ThatAreImpossible_Throw(double mean, double standardDeviation)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new NormalDistribution(mean, standardDeviation));
    }

    private static void AssertRelative(double expected, double actual, double tolerance = 5e-14)
    {
        Assert.Equal(expected, actual, tolerance * expected);
    }
}
