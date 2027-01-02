// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

public sealed class UncertaintyIntervalTests
{
    [Fact]
    public void AnIntervalKeepsItsKindLevelAndUnroundedLimits()
    {
        var confidence = UncertaintyInterval.Confidence(level: 0.95, lower: 0.08, upper: 0.22);
        Assert.Equal((EffectInterval.Confidence, 0.95, 0.08, 0.22),
            (confidence.Kind, confidence.Level, confidence.Lower, confidence.Upper));
        var credible = UncertaintyInterval.Credible(level: 0.9, lower: -0.1, upper: 0.3);
        Assert.Equal((EffectInterval.Credible, 0.9, -0.1, 0.3), (credible.Kind, credible.Level, credible.Lower, credible.Upper));

        Assert.Equal(confidence, UncertaintyInterval.Confidence(0.95, 0.08, 0.22));
        Assert.NotEqual(confidence, UncertaintyInterval.Credible(0.95, 0.08, 0.22));
        Assert.NotEqual(confidence, UncertaintyInterval.WithUnknownLevel(EffectInterval.Confidence, 0.08, 0.22));
    }

    [Theory]
    [InlineData(EffectInterval.Confidence)]
    [InlineData(EffectInterval.Credible)]
    public void AnUnknownLevelIsNullAndNotAGuess(EffectInterval kind)
    {
        var interval = UncertaintyInterval.WithUnknownLevel(kind, lower: 0.08, upper: 0.22);
        Assert.Null(interval.Level);
        Assert.Equal((kind, 0.08, 0.22), (interval.Kind, interval.Lower, interval.Upper));
    }

    [Theory]
    [InlineData(EffectInterval.None)]
    [InlineData((EffectInterval)3)]
    [InlineData((EffectInterval)(-1))]
    public void AnIntervalNeedsAKnownKind(EffectInterval kind) =>
        Assert.Throws<ArgumentOutOfRangeException>(nameof(kind), () => UncertaintyInterval.WithUnknownLevel(kind, 0, 1));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(-0.5)]
    [InlineData(95)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void ALevelIsStrictlyBetweenZeroAndOne(double level)
    {
        Assert.Throws<ArgumentOutOfRangeException>(nameof(level), () => UncertaintyInterval.Confidence(level, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(nameof(level), () => UncertaintyInterval.Credible(level, 0, 1));
    }

    [Theory]
    [InlineData(double.Epsilon)]
    [InlineData(0.99999999999999989)]
    public void ALevelCanBeCloseToEitherEnd(double level) =>
        Assert.Equal(level, UncertaintyInterval.Credible(level, 0, 1).Level);

    [Theory]
    [InlineData(double.NaN, 1, "lower")]
    [InlineData(double.NegativeInfinity, 1, "lower")]
    [InlineData(0, double.NaN, "upper")]
    [InlineData(0, double.PositiveInfinity, "upper")]
    [InlineData(1, 0, "upper")]
    public void TheLimitsAreFiniteAndInOrder(double lower, double upper, string name)
    {
        Assert.Throws<ArgumentException>(name, () => UncertaintyInterval.Confidence(0.95, lower, upper));
        Assert.Throws<ArgumentException>(name, () => UncertaintyInterval.Credible(0.95, lower, upper));
        Assert.Throws<ArgumentException>(name, () => UncertaintyInterval.WithUnknownLevel(EffectInterval.Credible, lower, upper));
    }

    [Theory]
    [InlineData(0.15, 0.15)]
    [InlineData(-1.1, -0.7)]
    [InlineData(0.9, 1.2)]
    public void TheLimitsCanBeEqualOrBeyondTheProbabilityScale(double lower, double upper)
    {
        var interval = UncertaintyInterval.Confidence(0.95, lower, upper);
        Assert.Equal((lower, upper), (interval.Lower, interval.Upper));
    }
}
