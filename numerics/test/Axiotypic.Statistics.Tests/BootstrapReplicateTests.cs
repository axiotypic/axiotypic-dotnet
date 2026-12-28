// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public sealed class BootstrapReplicateTests
{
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
