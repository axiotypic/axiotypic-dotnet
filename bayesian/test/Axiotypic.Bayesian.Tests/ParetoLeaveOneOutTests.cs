// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

public sealed class ParetoLeaveOneOutTests
{
    // ArviZ 0.22.0 psislw(-ll, reff=efficiency), numpy.logaddexp.reduce(logWeights + ll).
    [Theory]
    [InlineData(400, 0.33, 1, 0.35974659144491855, -0.39860095836010495)]
    [InlineData(900, 0.82, 1, 0.7720593883611664, -1.4522063978232602)]
    [InlineData(400, 0.33, 0.36, 0.35325582662017213, -0.3986343490575652)]
    [InlineData(467, 0.58, 1, 0.562924948786331, -0.8331400604931805)]
    [InlineData(213, 0.41, 0.3, 0.426915525268412, -0.519112186619386)]
    [InlineData(1037, 0.45, 0.63, 0.45269580574877866, -0.5924116873926244)]
    [InlineData(400, -0.24, 1, -0.7669092474134382, 0.21503800052836233)]
    public void ShapeAndHeldOutLogDensityMatchArviZ(int draws, double power, double efficiency,
        double expectedShape, double expectedElpd)
    {
        var terms = Enumerable.Range(0, draws).Select(i => power * Math.Log((i + 0.5) / draws)).ToArray();
        var (elpd, k) = ParetoLeaveOneOut.Estimate(terms, efficiency);
        Assert.Equal(expectedShape, k, 10);
        Assert.Equal(expectedElpd, elpd, 10);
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
