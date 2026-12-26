// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Integration;

public sealed class IntegrationExtrapolationTests
{
    private const double Infinity = double.PositiveInfinity;

    [Theory]
    [InlineData(1, 1, -0.5)]
    [InlineData(1, 1, -0.9)]
    [InlineData(-3, 1, -0.7)]
    [InlineData(1000, 1, -0.5)]
    [InlineData(1e4, 1, -0.3)]
    [InlineData(0.1, 0.7, -0.5)]
    [InlineData(777.7, 0.0123, -0.4)]
    public void ASingularityAtALimitOtherThanZeroConverges(double limit, double width, double power)
    {
        foreach (var other in new[] { limit + width, limit - width })
        {
            var result = Integrate.GaussKronrod(x => Math.Pow(Math.Abs(x - limit), power), limit, other);
            var expected = Math.Pow(Math.Abs(other - limit), power + 1) / (power + 1);
            Assert.True(result.Converged, result.ToString());
            Assert.Equal(expected, Math.Abs(result.Value), Math.Max(1e-10, 1e-10 * expected));
            Assert.Equal(other > limit, result.Value > 0);
            Assert.InRange(result.EstimatedAbsoluteError, 1e-16, Math.Max(1e-10, 1e-10 * expected));
            Assert.Equal(result with { Value = -result.Value },
                Integrate.GaussKronrod(x => Math.Pow(Math.Abs(x - limit), power), other, limit));
        }
    }

    [Theory]
    [InlineData(-0.3, -0.5)]
    [InlineData(-0.5, -0.3)]
    public void ALooserToleranceAlsoConverges(double lowerPower, double upperPower)
    {
        // At some tolerances, the interval beside each limit has an error within the tolerance, but the two together do
        // not. The solver must then extrapolate the one that it set aside first.
        const double expected = 2.505795576340679; // The beta function at 0.7 and 0.5, from mpmath with 30 digits.
        for (var i = 40; i <= 180; i++)
        {
            var tolerance = Math.Pow(10, -i / 20.0);
            var options = new IntegrationOptions { AbsoluteTolerance = 0, RelativeTolerance = tolerance };
            var result = Integrate.GaussKronrod(x => Math.Pow(x - 5000, lowerPower) * Math.Pow(5001 - x, upperPower),
                5000, 5001, options);
            Assert.True(result.Converged, $"{tolerance}: {result}");
            Assert.Equal(expected, result.Value, tolerance * expected);
        }
    }

    [Fact]
    public void ALogarithmTimesAPowerConverges()
    {
        var result = Integrate.GaussKronrod(x => Math.Log(x - 1) / Math.Sqrt(x - 1), 1, 2);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(-4, result.Value, 4e-10);
    }

    [Fact]
    public void ExtrapolationTakesNoCallsAndReplacesTheIntervalsBesideTheLimit()
    {
        // The interval beside the limit becomes too narrow after 45 splits.
        var result = Integrate.GaussKronrod(x => 1 / Math.Sqrt(x - 1), 1, 2);
        Assert.True(result.Converged, result.ToString());
        Assert.InRange(result.Evaluations, 15 * (2 * 45 + 1), 15 * (2 * 47 + 1));
        Assert.InRange(result.Subintervals, 2, 30);
    }

    [Fact]
    public void TermsThatGrowBeforeTheyShrinkConverge()
    {
        // The integrand is close to zero until x is within about 0.01 of the limit, so the first terms grow.
        var result = Integrate.GaussKronrod(x => Math.Exp(-1000 * (x - 1)) / Math.Sqrt(x - 1), 1, 2);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(Math.Sqrt(Math.PI / 1000), result.Value, 1e-10);
    }

    [Fact]
    public void TheEstimatedErrorAllowsForTermsThatShrinkSlowly()
    {
        // The integral of u^-0.95 log(1 + 1/u) from 0 to 1, from mpmath with 40 digits.
        const double expected = 400.7796418309904;
        var result = Integrate.GaussKronrod(x => Math.Pow(x - 0.1, -0.95) * Math.Log(1 + 1 / (x - 0.1)), 0.1, 1.1);
        Assert.Equal(IntegrationStatus.RoundoffLimit, result.Status);
        Assert.Equal(expected, result.Value, result.EstimatedAbsoluteError);
        Assert.Equal(expected, result.Value, 1e-3);
    }

    [Fact]
    public void RoundedSplitPointsDoNotSpoilTheExtrapolation()
    {
        // The width is not a multiple of a large power of two times the spacing of doubles, so the split points round.
        const double lower = 0.3;
        const double upper = 0.3123;
        const double width = upper - lower;
        var options = new IntegrationOptions { AbsoluteTolerance = 0 };
        var result = Integrate.GaussKronrod(x => Math.Pow(x - lower, -0.9) * (1 - (x - lower)), lower, upper, options);
        var expected = 10 * Math.Pow(width, 0.1) - Math.Pow(width, 1.1) / 1.1;
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(expected, result.Value, 1e-10 * expected);
    }

    [Fact]
    public void ABreakpointHandlesASingularityInsideTheRange()
    {
        var options = new IntegrationOptions { Breakpoints = new double[] { 0.3 } };
        var result = Integrate.GaussKronrod(x => 1 / Math.Sqrt(Math.Abs(x - 0.3)), 0, 1, options);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(2 * (Math.Sqrt(0.3) + Math.Sqrt(0.7)), result.Value, 2e-10);
    }

    [Fact]
    public void TheTwoTailsAtABreakpointStaySeparate()
    {
        // Both tails use the same coordinates, so extrapolating one must not remove the other.
        var options = new IntegrationOptions { Breakpoints = new double[] { 1 } };
        var result = Integrate.GaussKronrod(x => (x < 1 ? 1 : 3) * Math.Exp(-Math.Abs(x - 1)) / Math.Sqrt(Math.Abs(x - 1)),
            -Infinity, Infinity, options);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(4 * Math.Sqrt(Math.PI), result.Value, 1e-9);
    }

    [Theory]
    [InlineData(1e-300)]
    [InlineData(1e300)]
    public void TheScaleOfTheIntegrandDoesNotMatter(double scale)
    {
        var options = new IntegrationOptions { AbsoluteTolerance = 0 };
        var result = Integrate.GaussKronrod(x => scale / Math.Sqrt(x - 1), 1, 2, options);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(2, result.Value / scale, 1e-12);
    }

    [Theory]
    [InlineData(1e-13, -0.8)]
    [InlineData(3e-14, -0.8)]
    [InlineData(2e-14, -0.5)]
    [InlineData(1e-14, -0.5)]
    [InlineData(3e-15, -0.8)]
    public void AShapeThatChangesBesideTheLimitIsNotExtrapolated(double shift, double power)
    {
        // Far from the limit, the shift hardly matters. The early terms predict the integral without it, which is wrong by
        // shift^(power + 1) / (power + 1).
        var result = Integrate.GaussKronrod(x => Math.Pow(x - 1 + shift, power), 1, 2);
        var missing = Math.Pow(shift, power + 1) / (power + 1);
        var expected = Math.Pow(1 + shift, power + 1) / (power + 1) - missing;
        Assert.Equal(IntegrationStatus.RoundoffLimit, result.Status);
        Assert.Equal(expected, result.Value, result.EstimatedAbsoluteError);
        Assert.Equal(expected, result.Value, 0.01 * missing);
    }

    [Theory]
    [InlineData(0, 1, -1)]
    [InlineData(0, 1, -1.5)]
    [InlineData(-2, 1, -1.5)]
    // The early terms follow the inverse square root, which converges.
    [InlineData(1, 1e-6, -1.5)]
    [InlineData(1, 1e-10, -1.5)]
    [InlineData(1, 1e-9, -1.2)]
    [InlineData(1, 1e-6, -1.05)]
    public void ADivergentIntegralDoesNotConverge(double root, double scale, double power)
    {
        var result = Integrate.GaussKronrod(x => root / Math.Sqrt(x - 1) + scale * Math.Pow(x - 1, power), 1, 2);
        Assert.Equal(IntegrationStatus.RoundoffLimit, result.Status);
        Assert.InRange(result.EstimatedAbsoluteError, 1e-7, Infinity);
    }

    [Fact]
    public void AnIntegralThatConvergesWithoutExtrapolationKeepsEveryInterval()
    {
        var options = new IntegrationOptions { AbsoluteTolerance = 1e-5 };
        var result = Integrate.GaussKronrod(x => 1 / Math.Sqrt(x - 1), 1, 2, options);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(2, result.Value, 1e-5);
        Assert.Equal(15 * (2 * result.Subintervals - 1), result.Evaluations);
    }
}
