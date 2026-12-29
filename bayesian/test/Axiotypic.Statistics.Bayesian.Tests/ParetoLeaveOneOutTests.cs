// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed class ParetoLeaveOneOutTests
{
    public static TheoryData<int, double, double> ArviZCases => [.. ParetoSmoothingReference.Cases];

    [Theory]
    [MemberData(nameof(ArviZCases))]
    public void ShapeAndHeldOutLogDensityMatchArviZ(int draws, double power, double efficiency)
    {
        var reference = ParetoSmoothingReference.Find(draws, power, efficiency);
        var (elpd, k) = ParetoLeaveOneOut.Estimate(reference.Numbers("logLikelihood"), efficiency);
        Assert.Equal(reference.Number("paretoK"), k, 5e-11);
        Assert.Equal(reference.Number("elpd"), elpd, 5e-11);
    }

    [Fact]
    public void EveryArviZCaseIsInTheFile()
    {
        Assert.Equal(8, ArviZCases.Count);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(21)]
    [InlineData(22)]
    [InlineData(23)]
    [InlineData(24)]
    public void FewerThanTwentyFiveDrawsLeaveTheRatiosUnsmoothed(int draws)
    {
        // Likelihoods 1, 1/2, ..., 1/draws give raw ratios 1, 2, ..., draws.
        var terms = Enumerable.Range(1, draws).Select(i => -Math.Log(i)).ToArray();
        var (elpd, shape) = ParetoLeaveOneOut.Estimate(terms, 1);

        Assert.Equal(double.PositiveInfinity, shape);
        Assert.Equal(Math.Log(2.0 / (draws + 1)), elpd, 1e-13);
    }

    [Fact]
    public void FiveDistinctRatiosAboveTheCutoffSufficeForAFit()
    {
        var sorted = Enumerable.Range(1, 25).Select(i => Math.Log(i)).ToArray();
        var (shape, tail) = ParetoLeaveOneOut.FitTail(sorted, 1);

        Assert.True(double.IsFinite(shape));
        Assert.Equal(5, tail.Length);
    }

    [Fact]
    public void ADrawTiedWithTheCutoffCannotSupplyTheFifthExcess()
    {
        // With 29 draws the tail has five places. The fifth and sixth ratios are equal.
        var sorted = Enumerable.Range(1, 29).Select(i => Math.Log(i)).ToArray();
        sorted[5] = sorted[4];
        var (shape, tail) = ParetoLeaveOneOut.FitTail(sorted, 1);

        Assert.Equal(double.PositiveInfinity, shape);
        Assert.Empty(tail);
    }

    [Fact]
    public void ConstantAndUnresolvedTailsAreDistinctEvenWhenExponentialsUnderflow()
    {
        var (value, shape) = ParetoLeaveOneOut.Estimate([-1001d, -1001d], 1);
        Assert.Equal(-1001, value);
        Assert.Equal(double.NegativeInfinity, shape);
        var (raw, warning) = ParetoLeaveOneOut.Estimate([-2000d, -1000d], 1);
        Assert.Equal(-2000 + Math.Log(2), raw);
        Assert.Equal(double.PositiveInfinity, warning);
    }
}
