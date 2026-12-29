// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Mixed models whose fit must not depend on the order of the varying columns.</summary>
/// <remarks>
/// The search uses a triangular factor of the group covariance. The order of the columns decides which derivatives the
/// factor has no entry for, and a search can stop where only those are not zero.
/// </remarks>
public sealed class MixedColumnOrderTests
{
    [Theory]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood, -44.4704400387556, 0.0486604036702, 0.101622209999, 0.212227453663)]
    [InlineData(MixedModelMethod.MaximumLikelihood, -43.7419400045991, 0.0433042313057, 0.0874012782906, 0.176402702842)]
    public void BothOrdersReachAMaximumWithACorrelationOfOne(MixedModelMethod method, double maximum, double intercept,
        double covariance, double slope)
    {
        // The references come from Newton's method on the dense marginal likelihood in 40-digit arithmetic (mpmath). There
        // the derivative with respect to the covariance has no negative eigenvalue. The covariances are relative to the
        // residual variance. In the order (1, x), a search stops 0.00078 (REML) or 0.00004 (ML) below the maximum.
        double[] x = [0, -3, -2, 2, 2, 0, 2, -3, -2, -1, 1, -3, 2, -1, 1, -1, -3, 1, -1, -1, 3, 0, -3, -2];
        var y = Response.Gaussian([-0.4, 0.6, 2, -0.1, 1.7, 1.9, -0.7, -2.3, 1.5, 1.4, -0.8, -0.4, -3.4, -1, -1.2, 3.2, 0, 0.6,
            1.5, -0.4, -4.4, 0.2, 1.7, 3.1]);
        foreach (var order in Orders(2))
        {
            var fit = Fit(y, Link.Identity, 6, [x], order, method, 1e-8);
            Assert.Equal(maximum, fit.LogLikelihood, 1e-8);
            Assert.True(fit.IsSingular);
            var (first, second) = (Array.IndexOf(order, 0), Array.IndexOf(order, 1));
            var fitted = fit.Varying[0].Covariance;
            Assert.Equal(intercept, fitted[first, first] / fit.Dispersion, 1e-6);
            Assert.Equal(covariance, fitted[first, second] / fit.Dispersion, 1e-6);
            Assert.Equal(slope, fitted[second, second] / fit.Dispersion, 1e-6);
        }
    }

    [Fact]
    public void EveryOrderReachesTheMaximumNearASingularFactor()
    {
        // The reference is the highest value from 60 random starts of BFGS (SciPy) on the dense marginal likelihood, which all
        // end there. A search stops 5.6e-6 below it in two orders. In one of them, (x, z, 1), no diagonal of the factor is
        // small enough to count as zero.
        double[] x = [1, 2, -3, -2, 1, -1, 1, -3, 1, -3, 3, -1, 3, -1, 2, 3, -3, -3, 0, -1, -2, 0, 0, 3, -2, 2, 2, 3, -3, -1, 2, 0,
            2, -1, 1, -2];
        double[] z = [2, -2, 2, -3, 0, -2, -1, -3, 1, -2, -3, 2, 3, 1, 3, 2, 3, 2, -1, 0, -2, -3, 0, 1, -2, 2, 1, -2, -2, -3, 1, 0,
            -3, -1, -3, 3];
        var y = Response.Gaussian([-1.6, 2.9, -0.2, 0.8, -2.9, 4, -1.9, -0.8, -1.5, 1, -1.9, 2.1, 1.2, -2.8, 2, -0.7, 1.7, 2.1, 2,
            0.1, 3.4, -1.2, 0.1, 0.9, -2.8, -0.3, 0, 1.9, 2.6, 2.6, -3.4, -0.3, -0.2, -4.7, 0.2, -1.7]);
        foreach (var order in Orders(3))
        {
            Assert.Equal(-77.7740816890, Fit(y, Link.Identity, 6, [x, z], order).LogLikelihood, 1e-6);
        }
    }

    [Fact]
    public void BothOrdersReachTheMaximumForCounts()
    {
        // The reference is the highest value from 40 random starts of BFGS (SciPy) on a separate Laplace approximation. In the
        // order (1, x), a search stops 0.00077 below it.
        double[] x = [-1, -2, 1, 1, 3, 0, 3, 3, 1, -2, -1, -3, -3, -1, 3, 1, 0, 1, 0, -3, -1, -1, 3, -3];
        var y = Response.Poisson([2, 6, 4, 2, 5, 2, 11, 7, 2, 2, 3, 4, 5, 4, 1, 3, 1, 3, 4, 1, 3, 4, 4, 1]);
        foreach (var order in Orders(2))
        {
            Assert.Equal(-46.3622573255, Fit(y, Link.Log, 6, [x], order).LogLikelihood, 1e-6);
        }
    }

    [Theory]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood)]
    [InlineData(MixedModelMethod.MaximumLikelihood)]
    public void RandomResponsesReachTheExactMaximumInEveryOrder(MixedModelMethod method)
    {
        // The responses are noise, so most maxima are singular. Every group has the same times, so they have a closed form.
        const int streams = 60;
        var time = Enumerable.Range(0, 30).Select(i => i % 5.0).ToArray();
        var ranks = new int[4];
        for (var stream = 0; stream < streams; stream++)
        {
            var y = MixedOriginTests.Simulate(stream, 6, 5, [0, 0, 0], 0);
            var (maximum, rank) = MixedOriginTests.Maximum(y, 6, 5, 3, method);
            ranks[rank]++;
            foreach (var order in Orders(3))
            {
                var fit = Fit(Response.Gaussian(y), Link.Identity, 6, [time, [.. time.Select(t => t * t)]], order, method);
                Assert.True(Math.Abs(maximum - fit.LogLikelihood) < 1e-6,
                    $"Stream {stream}, order {string.Join(' ', order)}: {fit.LogLikelihood:R} is not {maximum:R}.");
            }
        }

        Assert.InRange(ranks[1], 20, streams);
    }

    // Every order of the columns. The first is the intercept.
    private static int[][] Orders(int columns) => columns == 2 ? [[0, 1], [1, 0]]
        : [[0, 1, 2], [0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0]];

    // The population columns keep their order. Only the varying ones move.
    private static MixedModelFit Fit(Response response, Link link, int groups, double[][] predictors, int[] order,
        MixedModelMethod method = MixedModelMethod.Automatic, double tolerance = 1e-6)
    {
        double[][] columns = [[.. predictors[0].Select(_ => 1.0)], .. predictors];
        var rows = columns[0].Length;
        var keys = Enumerable.Range(0, rows).Select(i => i / (rows / groups)).ToArray();
        var spec = new RegressionSpec(Design(Enumerable.Range(0, columns.Length)), response, link)
            .WithVarying(MixedOriginTests.Groups(keys, "group"), Design(order), Covariance.Unstructured);
        return GeneralizedLinearMixedModel.Fit(spec, method, tolerance: tolerance).GetFitOrThrow();

        DesignMatrix Design(IEnumerable<int> selection) => selection.Aggregate(new DesignMatrixBuilder(),
            (builder, j) => builder.Continuous<double>($"x{j}", columns[j])).Build();
    }
}
