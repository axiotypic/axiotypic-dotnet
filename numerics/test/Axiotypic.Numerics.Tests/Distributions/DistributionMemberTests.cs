// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Distributions;

/// <summary>Checks the log density, the probability between two values and the range for a level.</summary>
public sealed class DistributionMemberTests
{
    private static readonly double[] s_levels = [1e-3, 0.1, 0.5, 0.8, 0.9, 0.95, 0.999999];

    [Fact]
    public void LogDensity_IsTheLogarithmOfTheDensity()
    {
        foreach (var (name, distribution) in DistributionTests.All)
        {
            var compared = 0;

            foreach (var probability in new[] { 1e-200, 1e-9, 0.01, 0.3, 0.5, 0.8, 1 - 1e-6 })
            {
                var x = distribution.Quantile(probability);
                var density = distribution.Density(x);
                var logDensity = distribution.LogDensity(x);

                if (density is > 1e-300 and < 1e300)
                {
                    // The log density of a gamma distribution corrects for the rounding of the rate times the value. The
                    // density does not, and a large shape magnifies it.
                    var rounding = distribution is GammaDistribution gamma
                        ? DoubleConstants.MachineEpsilon * Math.Abs((gamma.Rate * x) - gamma.Shape)
                        : 0.0;
                    var tolerance = (1e-13 * Math.Max(Math.Abs(logDensity), 1.0)) + rounding;
                    Assert.True(
                        Math.Abs(logDensity - Math.Log(density)) <= tolerance,
                        $"{name} at {x:R}: {logDensity:R} is not the logarithm of {density:R}.");
                    compared++;
                }
                else
                {
                    Assert.True(
                        density >= 0.0 && (density < 1.0 ? logDensity < -690.0 : logDensity > 690.0),
                        $"{name} at {x:R}: {logDensity:R} does not suit a density of {density:R}.");
                }
            }

            Assert.True(compared > 0, $"{name}: no density could be compared.");
        }
    }

    [Fact]
    public void LogDensity_OutsideTheLimits_IsNegativeInfinity()
    {
        foreach (var (name, distribution) in DistributionTests.All)
        {
            var isBelow = double.IsFinite(distribution.Minimum);
            var below = isBelow ? Math.BitDecrement(distribution.Minimum) : double.NegativeInfinity;
            var isAbove = double.IsFinite(distribution.Maximum);
            var above = isAbove ? Math.BitIncrement(distribution.Maximum) : double.PositiveInfinity;

            Assert.True(distribution.LogDensity(below) == double.NegativeInfinity, name);
            Assert.True(distribution.LogDensity(above) == double.NegativeInfinity, name);
        }
    }

    [Fact]
    public void LogDensity_AtALimit_IsExact()
    {
        Assert.Equal(double.PositiveInfinity, new ChiSquaredDistribution(1).LogDensity(0));
        Assert.Equal(Math.Log(0.5), new ChiSquaredDistribution(2).LogDensity(0));
        Assert.Equal(double.NegativeInfinity, new ChiSquaredDistribution(3).LogDensity(0));
        Assert.Equal(double.PositiveInfinity, new FDistribution(1, 5).LogDensity(0));
        Assert.Equal(0.0, new FDistribution(2, 5).LogDensity(0));
        Assert.Equal(double.PositiveInfinity, new GammaDistribution(0.9, 3).LogDensity(0));
        Assert.Equal(Math.Log(3), new GammaDistribution(1, 3).LogDensity(0));
        Assert.Equal(double.NegativeInfinity, new GammaDistribution(1.1, 3).LogDensity(0));
        Assert.Equal(Math.Log(3), new ExponentialDistribution(3).LogDensity(0));
        Assert.Equal(double.PositiveInfinity, new BetaDistribution(0.9, 3).LogDensity(0));
        Assert.Equal(Math.Log(3), new BetaDistribution(1, 3).LogDensity(0));
        Assert.Equal(double.NegativeInfinity, new BetaDistribution(1, 3).LogDensity(1));
        Assert.Equal(Math.Log(4), new BetaDistribution(4, 1).LogDensity(1));
        Assert.Equal(double.PositiveInfinity, new BetaDistribution(4, 0.5).LogDensity(1));
        Assert.Equal(double.NegativeInfinity, new LogNormalDistribution(0, 1).LogDensity(0));
        Assert.Equal(double.NegativeInfinity, new TriangularDistribution(1, 2, 3).LogDensity(1));
        Assert.Equal(double.NegativeInfinity, new TriangularDistribution(1, 2, 3).LogDensity(3));
        Assert.Equal(Math.Log(0.5), new TriangularDistribution(1, 1, 5).LogDensity(1), 1e-15);
    }

    [Fact]
    public void LogDensity_WhereTheDensityIsOutOfRange_IsFinite()
    {
        // The references are mpmath's. The density itself is extremely small or overflows.
        Check(-800.9189385332047, NormalDistribution.Standard, 40);
        Check(712.8824402949494, new NormalDistribution(0, 1e-310), 0);
        Check(713.5755874755095, new HalfNormalDistribution(1e-310), 0);
        Check(-239277.10943795933, new LogNormalDistribution(0, 1), 1e300);
        Check(-919.6477428364984, new GammaDistribution(3, 2), 1e-200);
        Check(-721.153515921425, new HalfStudentTDistribution(0.01, 1e-10), 1e308);
        Check(-722.385560797841, new StudentTDistribution(0.01, -1e308, 1e-3), 1e308);

        // Twice the argument, or its ratio to the shape, is too large for a double.
        Check(-1e308, new GammaDistribution(1, 1), 1e308);
        Check(-1.5e308, new GammaDistribution(0.005, 3), 5e307);
        Check(-5e306, new ChiSquaredDistribution(0.01), 1e307);

        // The density at the mode of a triangle is two over its width.
        Check(Math.Log(2) - Math.Log(3e-320), new TriangularDistribution(0, 1e-320, 3e-320), 1e-320);

        static void Check(double expected, ContinuousDistribution distribution, double x)
        {
            Assert.True(distribution.Density(x) is < 1e-300 or > 1e300);
            Assert.Equal(expected, distribution.LogDensity(x), 1e-14 * Math.Abs(expected));
        }
    }

    [Fact]
    public void ProbabilityBetween_KeepsTheDigitsOfASmallProbability()
    {
        // Subtracting two cumulative probabilities gives zero for the first of these. The references are mpmath's.
        var normal = NormalDistribution.Standard;
        Assert.Equal(0.0, normal.CumulativeProbability(10) - normal.CumulativeProbability(9));
        AssertRelative(1.1285122074235991e-19, normal.ProbabilityBetween(9, 10));
        AssertRelative(1.1285122074235991e-19, normal.ProbabilityBetween(-10, -9));
        AssertRelative(0.8185946141203637, normal.ProbabilityBetween(-1, 2));
        AssertRelative(0.03943187216207404, normal.ProbabilityBetween(0.1, 0.2), 1e-14);
        AssertRelative(4.000000000000001e-21, new ExponentialDistribution(0.2).ProbabilityBetween(1e-20, 3e-20));
    }

    [Fact]
    public void ProbabilityBetween_ExponentialRetainsNarrowIntervalsInEitherTail()
    {
        var exponential = new ExponentialDistribution(2);

        // The density changes by less than 4e-14 across each interval.
        foreach (var lower in new[] { 0.25, 1.0, 100.0 })
        {
            var upper = Math.BitIncrement(lower);
            var expected = 2.0 * Math.Exp(-2.0 * lower) * (upper - lower);
            AssertRelative(expected, exponential.ProbabilityBetween(lower, upper), 4e-14);
        }
    }

    [Fact]
    public void ProbabilityBetween_MatchesClosedForms()
    {
        var uniform = new BetaDistribution(1, 1);
        var exponential = new ExponentialDistribution(1);

        foreach (var (lower, upper) in new[] { (0.1, 0.2), (0.25, 0.75), (0.4, 0.95), (0.9, 0.99) })
        {
            Assert.Equal(upper - lower, uniform.ProbabilityBetween(lower, upper), 4e-16);
            Assert.Equal(
                Math.Exp(-lower) - Math.Exp(-upper), exponential.ProbabilityBetween(lower, upper), 4e-16);
        }
    }

    [Fact]
    public void ProbabilityBetween_TheLimitsOfADistribution_IsOne()
    {
        foreach (var (name, distribution) in DistributionTests.All)
        {
            Assert.True(distribution.ProbabilityBetween(distribution.Minimum, distribution.Maximum) == 1.0, name);
            Assert.True(
                distribution.ProbabilityBetween(double.NegativeInfinity, double.PositiveInfinity) == 1.0, name);

            var median = distribution.Quantile(0.5);
            Assert.True(distribution.ProbabilityBetween(median, median) == 0.0, name);
            Assert.Equal(
                distribution.CumulativeProbability(median),
                distribution.ProbabilityBetween(double.NegativeInfinity, median),
                1e-15);
            Assert.Equal(
                distribution.UpperProbability(median),
                distribution.ProbabilityBetween(median, double.PositiveInfinity),
                1e-15);
        }
    }

    [Fact]
    public void ProbabilityBetween_ValuesInTheWrongOrder_Throws()
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(
            () => NormalDistribution.Standard.ProbabilityBetween(1, 0.9));
        Assert.Equal("upper", error.ParamName);
    }

    [Fact]
    public void ProbabilityBetween_NaN_IsNaN()
    {
        Assert.Equal(double.NaN, NormalDistribution.Standard.ProbabilityBetween(double.NaN, 1));
        Assert.Equal(double.NaN, NormalDistribution.Standard.ProbabilityBetween(1, double.NaN));
    }

    [Fact]
    public void GetInterval_LeavesOutTheSameProbabilityOnEachSide()
    {
        foreach (var (name, distribution) in DistributionTests.All)
        {
            foreach (var level in s_levels)
            {
                var (lower, upper) = distribution.GetInterval(level);
                var tail = (1.0 - level) / 2.0;

                var (expectedLower, expectedUpper) = (distribution.Quantile(tail), distribution.UpperQuantile(tail));

                if (level > 0.5)
                {
                    Assert.True(lower == expectedLower, $"{name}, lower, {level}");
                    Assert.True(upper == expectedUpper, $"{name}, upper, {level}");
                }
                else
                {
                    // A distribution around a center finds the width from the level itself, so it rounds differently.
                    AssertRelative(expectedLower, lower, 1e-13);
                    AssertRelative(expectedUpper, upper, 1e-13);
                }

                Assert.True(lower <= upper, $"{name}, {level}: {lower:R} to {upper:R}");
            }
        }
    }

    [Fact]
    public void GetInterval_OfALevelNearZero_HasOrderedEnds()
    {
        foreach (var (name, distribution) in DistributionTests.All)
        {
            foreach (var level in new[] { 1e-300, 1e-17, 1e-16, 3e-16, 1e-15, 1e-14, 1e-12 })
            {
                // A probability between two values needs them in order.
                var (lower, upper) = distribution.GetInterval(level);
                var probability = distribution.ProbabilityBetween(lower, upper);
                Assert.True(probability <= 1e-11, $"{name}, {level}: {lower:R} to {upper:R}");
            }
        }

        // The two quantiles of this one are in the wrong order.
        var gamma = new GammaDistribution(0.5, 1);
        Assert.Equal((gamma.Quantile(0.5), gamma.Quantile(0.5)), gamma.GetInterval(1e-16));
    }

    [Theory]
    [InlineData(0.8, -1.2815515655446004, 1.2815515655446004)]
    [InlineData(0.95, -1.959963984540054, 1.959963984540054)]
    public void GetInterval_OfANormalDistribution_MatchesPrintedTables(double level, double lower, double upper)
    {
        var interval = NormalDistribution.Standard.GetInterval(level);
        Assert.Equal(lower, interval.Lower, 1e-14);
        Assert.Equal(upper, interval.Upper, 1e-14);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(1.0)]
    [InlineData(-0.1)]
    [InlineData(95.0)]
    [InlineData(double.NaN)]
    public void GetInterval_ForAnImpossibleLevel_Throws(double level)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => NormalDistribution.Standard.GetInterval(level));
        Assert.Equal("level", error.ParamName);
    }

    private static void AssertRelative(double expected, double actual, double tolerance = 2e-15)
    {
        Assert.Equal(expected, actual, tolerance * Math.Abs(expected));
    }
}
