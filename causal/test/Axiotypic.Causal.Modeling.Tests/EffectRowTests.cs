// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Modeling;

public sealed class EffectRowTests
{
    [Theory]
    [InlineData(EffectMeasure.ControlMean)]
    [InlineData(EffectMeasure.TreatedMean)]
    [InlineData(EffectMeasure.MeanDifference)]
    public void OutcomeUnitsAllowAnyFiniteValue(EffectMeasure measure)
    {
        Assert.Equal(-32.5, Row(-32.5).Value);
        Assert.Equal(180, Row(180).Value);
        Assert.Throws<ArgumentOutOfRangeException>(() => Row(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => Row(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => Row(double.NegativeInfinity));

        EffectRow Row(double value) => new(measure, value, "A", "B", "Training rows");
    }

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

    [Fact]
    public void AnIntervalCanHaveNoWidth()
    {
        var row = new EffectRow(EffectMeasure.MeanDifference, 1, "A", "B", "Training rows", EffectInterval.Confidence, 1, 1);
        Assert.Equal(row.Lower, row.Upper);
    }

    // Where two arguments disagree, the error names the later one.
    [Theory]
    [InlineData(EffectInterval.Confidence, 0d, double.NaN, "upper")]
    [InlineData(EffectInterval.Credible, 0d, double.PositiveInfinity, "upper")]
    [InlineData(EffectInterval.Confidence, double.NaN, 1d, "lower")]
    [InlineData(EffectInterval.Credible, double.NegativeInfinity, 1d, "lower")]
    [InlineData(EffectInterval.Confidence, double.NaN, double.NaN, "lower")]
    [InlineData(EffectInterval.Confidence, null, 1d, "lower")]
    [InlineData(EffectInterval.Confidence, 0d, null, "upper")]
    [InlineData(EffectInterval.Confidence, null, null, "lower")]
    [InlineData(EffectInterval.Confidence, 1d, 0d, "upper")]
    [InlineData(EffectInterval.None, 0d, null, "lower")]
    [InlineData(EffectInterval.None, null, 1d, "upper")]
    [InlineData(EffectInterval.None, 0d, 1d, "lower")]
    public void AnErrorNamesTheLimitAtFault(EffectInterval interval, double? lower, double? upper, string name) =>
        Assert.Throws<ArgumentException>(name, () =>
            new EffectRow(EffectMeasure.MeanDifference, 1, "A", "B", "Training rows", interval, lower, upper));
}
