// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Counts how often intervals hold a true value of zero in simulated data.</summary>
internal static class CoverageSimulation
{
    internal const ulong Seed = 236;

    /// <summary>Gets the share of cases in which each interval holds zero.</summary>
    /// <param name="cases">The number of simulated sets of data. Case i uses child i of the seed.</param>
    /// <param name="intervals">Simulates one set of data and returns its intervals.</param>
    /// <param name="count">The number of intervals for each set of data.</param>
    internal static double[] Run(int cases, int count, Func<IRandomSource, (double Lower, double Upper)[]> intervals)
    {
        var held = new int[count];
        Parallel.For(0, cases, new ParallelOptions { CancellationToken = TestContext.Current.CancellationToken }, i =>
        {
            var results = intervals(new Philox(Seed, (uint)i));
            for (var j = 0; j < count; j++)
            {
                if (results[j].Lower <= 0 && results[j].Upper >= 0)
                {
                    Interlocked.Increment(ref held[j]);
                }
            }
        });
        var shares = Array.ConvertAll(held, value => (double)value / cases);
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Seed {Seed}, {cases} cases. Held: {string.Join(", ", shares)}"));
        return shares;
    }

    /// <summary>Checks a share against a figure that another simulation gave, rounded to a whole percentage.</summary>
    /// <remarks>
    /// The limit is four standard errors of the difference between the two simulations, and half a point for the
    /// rounding. If both simulate the same thing, about one check in 16,000 fails by chance.
    /// </remarks>
    internal static void Check(double published, int publishedCases, double share, int cases)
    {
        var limit = 4 * Math.Sqrt(published * (1 - published) * (1.0 / publishedCases + 1.0 / cases)) + 0.005;
        Assert.True(Math.Abs(share - published) <= limit, string.Create(CultureInfo.InvariantCulture,
            $"The other simulation held {published:P0}, and this one {share:P2}. The limit is {limit:P2}."));
    }

    /// <summary>Fits a line. The response is the errors alone, so the true slope is zero.</summary>
    internal static GaussianFit FitLine(double[] driver, double[] errors)
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("driver", driver).Build();
        return GeneralizedLinearModel.FitGaussian(
            new RegressionSpec(design, Response.Gaussian(errors), Link.Identity)).GetFitOrThrow();
    }

    internal static double Normal(IRandomSource random) => NormalDistribution.Standard.Sample(random);

    /// <summary>Draws a stationary series with a variance of one, in which each value keeps part of the one before.</summary>
    internal static double[] Autoregression(IRandomSource random, int count, double correlation)
    {
        var values = new double[count];
        values[0] = Normal(random);
        var scale = Math.Sqrt(1 - correlation * correlation);
        for (var i = 1; i < count; i++)
        {
            values[i] = correlation * values[i - 1] + scale * Normal(random);
        }

        return values;
    }
}
