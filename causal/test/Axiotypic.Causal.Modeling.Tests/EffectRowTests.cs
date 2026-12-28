// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Modeling;

public sealed class EffectRowTests
{
    [Theory]
    [InlineData(EffectInterval.Confidence)]
    [InlineData(EffectInterval.Credible)]
    public void AnIntervalKeepsItsMeaningAndItsUnroundedLimits(EffectInterval kind)
    {
        var row = new EffectRow(EffectMeasure.ProbabilityDifference, -0.9, "A", "B", "Training rows", kind, -1.1, -0.7);
        Assert.Equal(kind, row.Interval);
        Assert.Equal(-1.1, row.Lower);
        Assert.Equal(-0.7, row.Upper);
        Assert.Equal(-0.9, row.Value);
    }

    [Fact]
    public void AnEstimateMustBeOnItsScaleAndAnIntervalNeedsTwoOrderedLimits()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Row(-0.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Row(1.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Row(double.NaN));
        Assert.Throws<ArgumentException>(() => Row(0.5, EffectInterval.Confidence, 0.1));
        Assert.Throws<ArgumentException>(() => Row(0.5, EffectInterval.Credible, 0.9, 0.1));
        Assert.Throws<ArgumentException>(() => Row(0.5, EffectInterval.Credible, double.NegativeInfinity, 0.9));
        Assert.Throws<ArgumentException>(() => Row(0.5, EffectInterval.None, 0.1, 0.9));

        static EffectRow Row(double estimate, EffectInterval interval = EffectInterval.None,
            double? lower = null, double? upper = null) =>
            new(EffectMeasure.TreatedProbability, estimate, "A", "B", "Training rows", interval, lower, upper);
    }
}
