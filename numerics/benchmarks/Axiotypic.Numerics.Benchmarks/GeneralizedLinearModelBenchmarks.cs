// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics.Regression;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class GeneralizedLinearModelBenchmarks
{
    private RegressionSpec _logistic = null!;
    private RegressionSpec _poisson = null!;

    public static IEnumerable<DesignSize> Sizes =>
    [
        new(256, 2), new(256, 8), new(2048, 2), new(2048, 8),
        new(512, 11, Categorical: true), new(2048, 51, Categorical: true),
        new(20_000, 11, Categorical: true), new(20_000, 51, Categorical: true),
        new(20_000, 101, Categorical: true), new(20_000, 201, Categorical: true),
        new(20_000, 51), new(20_000, 201),
    ];

    [ParamsSource(nameof(Sizes))]
    public DesignSize Design { get; set; } = null!;

    [GlobalSetup]
    public void Setup()
    {
        var rng = new Pcg64Dxsm(4021);
        var builder = new DesignMatrixBuilder().Intercept();
        var observations = Design.Observations;
        var eta = new double[observations];
        Array.Fill(eta, 0.2);
        for (var j = 1; j < (Design.Categorical ? 2 : Design.Coefficients); j++)
        {
            var x = new double[observations];
            for (var i = 0; i < observations; i++)
            {
                x[i] = 2 * rng.NextDouble() - 1;
                eta[i] += x[i] * (j % 2 == 0 ? 0.6 : -0.4) / j;
            }

            builder.Continuous($"x{j}", x);
        }

        if (Design.Categorical)
        {
            var levels = Enumerable.Range(0, Design.Coefficients - 1).ToArray();
            var effects = Array.ConvertAll(levels, _ => rng.NextDouble() - 0.5);
            var values = new int[observations];
            for (var i = 0; i < observations; i++)
            {
                values[i] = (int)(rng.NextDouble() * levels.Length);
                eta[i] += effects[values[i]];
            }

            builder.Categorical("category", values, levels);
        }

        var design = builder.Build();
        var outcomes = new int[observations];
        var counts = new int[observations];
        for (var i = 0; i < observations; i++)
        {
            outcomes[i] = rng.NextBinomial(1, 1 / (1 + Math.Exp(-eta[i])));
            counts[i] = rng.NextPoisson(Math.Exp(eta[i] + 1));
        }

        _logistic = new RegressionSpec(design, Response.Bernoulli(outcomes), Link.Logit);
        _poisson = new RegressionSpec(design, Response.Poisson(counts), Link.Log);
        // Both count fits must succeed.
        _ = Logistic();
        _ = Poisson();
    }

    [Benchmark] public BinomialFit Logistic() => GeneralizedLinearModel.FitBinomial(_logistic).GetFitOrThrow();
    [Benchmark] public PoissonFit Poisson() => GeneralizedLinearModel.FitPoisson(_poisson).GetFitOrThrow();
}

/// <summary>The size of a design. The coefficients include the intercept.</summary>
/// <param name="Observations">The number of rows.</param>
/// <param name="Coefficients">The number of columns.</param>
/// <param name="Categorical">
/// Whether the design has one continuous and one categorical predictor. Otherwise every predictor is continuous.
/// </param>
public sealed record DesignSize(int Observations, int Coefficients, bool Categorical = false)
{
    // BenchmarkDotNet shows no more than 20 characters.
    public override string ToString() => $"{Observations}x{Coefficients}{(Categorical ? " category" : "")}";
}
