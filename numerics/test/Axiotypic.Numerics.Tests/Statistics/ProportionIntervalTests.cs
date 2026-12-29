// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Statistics;

public sealed class ProportionIntervalTests
{
    private const double Critical = 1.959963984540054;

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 10)]
    [InlineData(3, 10)]
    [InlineData(10, 10)]
    [InlineData(9, 1000)]
    [InlineData(1, int.MaxValue)]
    public void C02WilsonLimitsInvertTheScoreInequality(int successes, int trials)
    {
        var (lower, upper) = ProportionInterval.Wilson(successes, trials);
        var estimate = (double)successes / trials;
        Assert.InRange(lower, 0, estimate);
        Assert.InRange(upper, estimate, 1);
        // Bisect on either side of the estimate, independently of the quadratic formula.
        Assert.Equal(Boundary(0), lower, 1e-14);
        Assert.Equal(Boundary(1), upper, 1e-14);

        double Boundary(double outside)
        {
            var inside = estimate;
            for (var i = 0; i < 100; i++)
            {
                var p = (inside + outside) / 2;
                var score = successes - trials * p;
                if (score * score <= Critical * Critical * trials * p * (1 - p))
                    inside = p;
                else
                    outside = p;
            }

            return inside;
        }
    }

    [Fact]
    public void C02WaldDoesNotClipAndLogitUsesSuccessesAndFailures()
    {
        var wald = ProportionInterval.Wald(3, 10);
        Assert.Equal(0.015974234910674623, wald.Lower, 1e-12);
        Assert.Equal(0.5840257650893254, wald.Upper, 1e-12);
        Assert.True(ProportionInterval.Wald(1, 10).Lower < 0);
        Assert.True(ProportionInterval.Wald(9, 10).Upper > 1);
        var logit = ProportionInterval.Logit(3, 10);
        Assert.Equal(0.09976831557167733, logit.Lower, 1e-12);
        Assert.Equal(0.6236819273451222, logit.Upper, 1e-12);
        var mirrored = ProportionInterval.Logit(7, 10);
        Assert.Equal(1 - logit.Upper, mirrored.Lower, 1e-12);
        Assert.Equal(1 - logit.Lower, mirrored.Upper, 1e-12);
    }

    [Fact]
    public void C02EndpointsKeepTheThreeConventionsDistinct()
    {
        Assert.Equal((0.0, 0.0), ProportionInterval.Wald(0, 10));
        Assert.Equal((1.0, 1.0), ProportionInterval.Wald(10, 10));
        var none = ProportionInterval.Wilson(0, 10);
        var all = ProportionInterval.Wilson(10, 10);
        Assert.Equal(0, none.Lower);
        Assert.Equal(1, all.Upper);
        Assert.Equal(0.2775327998628892, none.Upper, 1e-12);
        Assert.Equal(1 - none.Upper, all.Lower, 1e-12);
        Assert.Throws<ArgumentOutOfRangeException>("successes", () => ProportionInterval.Logit(0, 10));
        Assert.Throws<ArgumentOutOfRangeException>("successes", () => ProportionInterval.Logit(10, 10));
    }

    [Fact]
    public void TheLevelCanApproachOneWithoutRoundingTheNormalQuantileToInfinity()
    {
        var level = Math.BitDecrement(1.0);
        var limits = ProportionInterval.Wilson(1, int.MaxValue, level);
        Assert.True(limits.Lower > 0 && limits.Upper < 1);
        Assert.True(ProportionInterval.Logit(1, int.MaxValue, level).Lower > 0);
        Assert.True(double.IsFinite(ProportionInterval.Wald(1, int.MaxValue, level).Lower));
        Assert.True(ProportionInterval.Wilson(3, 10, 0.9).Lower > ProportionInterval.Wilson(3, 10, 0.95).Lower);
    }

    [Fact]
    public void InvalidCountsAndLevelsNameTheArgument()
    {
        Assert.Throws<ArgumentOutOfRangeException>("trials", () => ProportionInterval.Wald(0, 0));
        Assert.Throws<ArgumentOutOfRangeException>("successes", () => ProportionInterval.Wilson(-1, 2));
        Assert.Throws<ArgumentOutOfRangeException>("successes", () => ProportionInterval.Logit(3, 2));
        foreach (var level in new[] { 0, 1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("level", () => ProportionInterval.Wald(1, 2, level));
            Assert.Throws<ArgumentOutOfRangeException>("level", () => ProportionInterval.Wilson(1, 2, level));
            Assert.Throws<ArgumentOutOfRangeException>("level", () => ProportionInterval.Logit(1, 2, level));
        }
    }
}
