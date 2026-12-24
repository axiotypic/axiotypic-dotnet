// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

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
