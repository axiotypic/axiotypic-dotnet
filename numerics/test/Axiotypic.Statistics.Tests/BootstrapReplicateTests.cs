// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public sealed class BootstrapReplicateTests
{
    [Theory]
    [InlineData(BootstrapIntervalMethod.Percentile)]
    [InlineData(BootstrapIntervalMethod.Basic)]
    [InlineData(BootstrapIntervalMethod.BiasCorrectedAndAccelerated)]
    public void NarrowIntervalsKeepBothSidesOfTheMedian(BootstrapIntervalMethod method)
    {
        // Both samples interpolate to 2p - 1. Rounding (1 - level) / 2 first would erase the level.
        var level = Math.ScaleB(1, -56);
        double[][] samples = [[-1, 1], [-1, 0, 1]];
        foreach (var values in samples)
        {
            var interval = Bootstrap.ConfidenceIntervalFromReplicates(0, values, level, method, jackknife: values);
            Assert.Equal(-level, interval.Lower);
            Assert.Equal(level, interval.Upper);
        }
    }

    [Fact]
    public void AJackknifeCorrectionKeepsTheWidthOfANarrowInterval()
    {
        // The replicate rank gives zero bias. Acceleration changes the limits by order level squared,
        // below the spacing of doubles at this level.
        var level = Math.ScaleB(1, -56);
        var interval = Bootstrap.ConfidenceIntervalFromReplicates(0, [-1, 1], level,
            BootstrapIntervalMethod.BiasCorrectedAndAccelerated, jackknife: [0, 0, 3]);
        Assert.Equal(-level, interval.Lower, 1e-14 * level);
        Assert.Equal(level, interval.Upper, 1e-14 * level);
    }

    [Fact]
    public void AnIndexThatRoundsToAnIntegerKeepsItsFraction()
    {
        // The double nearest 1/3 times three is exactly 1 - 2^-54, just below the second value.
        var interval = Bootstrap.ConfidenceIntervalFromReplicates(0, [-1, 0, 0, 1], 1.0 / 3,
            alternative: AlternativeHypothesis.Less);
        Assert.Equal(-Math.ScaleB(1, -54), interval.Upper);
    }

    [Fact]
    public void LimitsUseNeighborsInSortedOrderAndPreserveTiesAndInput()
    {
        // Multiplication by 37 permutes the indices. Each integer from 0 through 63 occurs twice.
        var values = Enumerable.Range(0, 128).Select(i => (double)((37 * i % 128) / 2)).ToArray();
        var copy = values.ToArray();
        var interval = Bootstrap.ConfidenceIntervalFromReplicates(32, values, 0.5);
        // Positions 31.75 and 95.25 interpolate between 15 and 16, then between 47 and 48.
        Assert.Equal(15.75, interval.Lower);
        Assert.Equal(47.25, interval.Upper);
        var basic = Bootstrap.ConfidenceIntervalFromReplicates(32, values, 0.5, BootstrapIntervalMethod.Basic);
        Assert.Equal(16.75, basic.Lower);
        Assert.Equal(48.25, basic.Upper);
        Assert.Equal(copy, values);
    }

    [Fact]
    public void PrecomputedLimitsMatchRWithMidrankTiesAndLinearInterpolation()
    {
        // ReferenceValues/intervals.R uses sd, qnorm, pnorm and quantile(type = 7). Delete-one means for [1,3,4,7,10].
        var reference = ReferenceFile.Find(ReferenceFile.Load("intervals.json").GetProperty("cases"), "bootstrap");
        double[] values = [5, 3, 4, 9, 7, 2, 6, 4, 2, 7, 6, 5, 3, 4, 5, 7, 4, 2, 3, 5];
        var copy = values.ToArray();
        const BootstrapIntervalMethod bca = BootstrapIntervalMethod.BiasCorrectedAndAccelerated;
        Assert.Throws<NumericsArgumentException>("jackknife", () =>
            Bootstrap.ConfidenceIntervalFromReplicates(5, values, method: bca));
        Assert.Throws<NumericsArgumentException>("jackknife", () =>
            Bootstrap.ConfidenceIntervalFromReplicates(5, values, method: bca, jackknife: [6]));
        var basic = Bootstrap.ConfidenceIntervalFromReplicates(5, values, 0.8, BootstrapIntervalMethod.Basic);
        Assert.Equal(3, basic.Lower);
        Assert.Equal(8, basic.Upper);
        var interval = Bootstrap.ConfidenceIntervalFromReplicates(5, values, 0.8, bca, jackknife: [6, 5.5, 5.25, 4.5, 3.75]);
        Assert.Equal(reference.GetProperty("standardError").GetDouble(), interval.StandardError, 5e-13);
        Assert.Equal(reference.GetProperty("lower").GetDouble(), interval.Lower, 5e-13);
        Assert.Equal(reference.GetProperty("upper").GetDouble(), interval.Upper, 5e-13);
        Assert.Equal(copy, values);
        var failed = Bootstrap.ConfidenceIntervalFromReplicates(5, values, method: bca, jackknife: [3, double.NaN, 6]);
        Assert.True(double.IsNaN(failed.Lower) && double.IsNaN(failed.Upper));
        Assert.Equal(basic.StandardError, failed.StandardError);
        Assert.Throws<ArgumentOutOfRangeException>(() => Bootstrap.ConfidenceIntervalFromReplicates(1, [2]));
    }
}
