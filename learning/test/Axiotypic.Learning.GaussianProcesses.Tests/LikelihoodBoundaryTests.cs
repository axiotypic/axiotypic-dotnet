// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.GaussianProcesses;

namespace Axiotypic.Learning.GaussianProcesses;

public sealed class LikelihoodBoundaryTests
{
    // 81m = 2^54 - 1, so the first response contributes (9m)²/(2k)
    // = 2^1024 - 2^970, exactly the overflow midpoint.
    private const double M = 222399981598543;
    private static readonly double s_variance = Math.ScaleB(M, -971);

    [Theory]
    [InlineData(-63, 190142.37602165958)]
    [InlineData(-4, 1.0627169067515416e23)]
    public void NormalizationKeepsItsLowBitsWhenResolvingAdjacentResponses(int exponent, double overflow)
    {
        // For x = 2^exponent and k = M × 2^-971 the boundary is
        // y₂ = x sqrt(−2k log(2πkx)). Each supplied response, in units
        // of 2^-537, is the first double above that threshold. Rounding
        // the normalization alone can move the threshold in either direction.
        var estimator = GaussianProcess.Exact(Kernels.Linear(s_variance), 0);
        var train = Tensor.Create(new double[] { 1, 0, 0, Math.ScaleB(1, exponent) }, [2, 2]);
        var token = TestContext.Current.CancellationToken;
        var upper = Math.ScaleB(overflow, -537);
        var model = estimator.Fit(train, [9 * M, Math.BitDecrement(upper)], cancellationToken: token);
        Assert.Equal(-double.MaxValue, model.LogMarginalLikelihood);
        Assert.Throws<OverflowException>(() => estimator.Fit(train, [9 * M, upper], cancellationToken: token));
    }

    [Theory]
    [InlineData(1.4282728289874306e277, 1.428272828987481e277)]
    [InlineData(1.4282728289874556e277, 1.4282728289874558e277)]
    public void OppositePivotScalesPreserveTheNormalizationSignAtTheOverflowMidpoint(double finite, double overflow)
    {
        var estimator = GaussianProcess.Exact(Kernels.Linear(s_variance), 0);
        // The normalization is -log(2πkx). Summing the two logs of magnitude
        // 640 separately can flip its sign. The second pair is one ulp apart.
        var train = Tensor.Create(new double[] { 1, 0, 0, finite }, [2, 2]);
        var token = TestContext.Current.CancellationToken;
        var model = estimator.Fit(train, [9 * M, 0], cancellationToken: token);
        Assert.Equal(-double.MaxValue, model.LogMarginalLikelihood);
        train[1, 1] = overflow;
        Assert.Throws<OverflowException>(() => estimator.Fit(train, [9 * M, 0], cancellationToken: token));
    }

    [Fact]
    public void NormalizationCanRequireMoreThan128BitsToResolveTheMidpoint()
    {
        // Approximate (2πk)^-2 by three squares. Each coordinate is the largest
        // double whose square fits in the remaining gap. The log normalization
        // is about 3.32e-49, then −1.59e-48 after one increment of the last entry.
        var train = Tensor.Create(new double[]
        {
            1, 0, 0, 0,
            0, 1.4282728289874556e277, 2.054847662643581e269, 1.7936708202930527e261,
        }, [2, 4]);
        var estimator = GaussianProcess.Exact(Kernels.Linear(s_variance), 0);
        var token = TestContext.Current.CancellationToken;
        var model = estimator.Fit(train, [9 * M, 0], cancellationToken: token);
        Assert.Equal(-double.MaxValue, model.LogMarginalLikelihood);
        train[1, 3] = Math.BitIncrement(train[1, 3]);
        Assert.Throws<OverflowException>(() => estimator.Fit(train, [9 * M, 0], cancellationToken: token));
    }

    [Theory]
    [InlineData(-72, 373.0668, 373.0669)]
    [InlineData(-71, 745.7576, 745.7578)]
    public void LikelihoodUsesTheUnroundedSubnormalPivotAtTheOverflowMidpoint(
        int exponent, double finite, double overflow)
    {
        // The second variance v = k × 2^(2e) rounds down to 101 or up to 405
        // subnormal units. In units of 2^-537 the second response crosses the
        // boundary at sqrt(-v log(4π²kv) / 2^-1074), about 373.066845 or 745.757780.
        var estimator = GaussianProcess.Exact(Kernels.Linear(s_variance), 0);
        var train = Tensor.Create(new double[] { 1, 0, 0, Math.ScaleB(1, exponent) }, [2, 2]);
        var token = TestContext.Current.CancellationToken;
        var model = estimator.Fit(train, [9 * M, Math.ScaleB(finite, -537)], cancellationToken: token);
        Assert.Equal(-double.MaxValue, model.LogMarginalLikelihood);
        Assert.Throws<OverflowException>(() =>
            estimator.Fit(train, [9 * M, Math.ScaleB(overflow, -537)], cancellationToken: token));
    }
}
