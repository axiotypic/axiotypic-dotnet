// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

/// <summary>Fits a Gaussian model, which includes a check for a column that is a combination of the columns before it.</summary>
/// <remarks>The check costs the most, as a share of a fit, for a design with few more rows than columns.</remarks>
[MemoryDiagnoser]
public class GaussianFitBenchmarks
{
    private RegressionSpec _spec = null!;

    public static IEnumerable<DesignSize> Sizes =>
        [new(30, 2), new(256, 8), new(1000, 10), new(2048, 51), new(20_000, 51), new(200, 100), new(150, 128)];

    [ParamsSource(nameof(Sizes))]
    public DesignSize Design { get; set; } = null!;

    [GlobalSetup]
    public void Setup()
    {
        // The first predictor is a time in Unix milliseconds within an hour. Every third one is a year.
        var rng = new Pcg64Dxsm(4021);
        var builder = new DesignMatrixBuilder().Intercept();
        for (var j = 1; j < Design.Coefficients; j++)
        {
            builder.Continuous($"x{j}", Fill(() => j == 1 ? 1_766_000_000_000 + rng.NextInt32(0, 3_600_000)
                : j % 3 == 0 ? rng.NextInt32(1980, 2020) : 2 * rng.NextDouble() - 1));
        }

        _spec = new RegressionSpec(builder.Build(), Response.Gaussian(Fill(rng.NextDouble)), Link.Identity);
        _ = Fit();

        double[] Fill(Func<double> next) => [.. Enumerable.Range(0, Design.Observations).Select(_ => next())];
    }

    [Benchmark] public GaussianFit Fit() => GeneralizedLinearModel.FitGaussian(_spec).GetFitOrThrow();
}
