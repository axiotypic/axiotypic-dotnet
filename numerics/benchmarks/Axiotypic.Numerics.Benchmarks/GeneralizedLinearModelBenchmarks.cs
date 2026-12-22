// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modelling;
using Axiotypic.Numerics.Regression;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class GeneralizedLinearModelBenchmarks
{
    private RegressionSpec _logistic = null!;
    private RegressionSpec _poisson = null!;

    [Params(256, 2048)]
    public int Observations { get; set; }

    // Includes the intercept.
    [Params(2, 8)]
    public int Coefficients { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var rng = new Pcg64Dxsm(4021);
        var builder = new DesignMatrixBuilder().Intercept();
        var eta = new double[Observations];
        Array.Fill(eta, 0.2);
        for (var j = 1; j < Coefficients; j++)
        {
            var x = new double[Observations];
            for (var i = 0; i < Observations; i++)
            {
                x[i] = 2 * rng.NextDouble() - 1;
                eta[i] += x[i] * (j % 2 == 0 ? 0.6 : -0.4) / j;
            }

            builder.Continuous($"x{j}", x);
        }

        var design = builder.Build();
        var outcomes = new int[Observations];
        var counts = new int[Observations];
        for (var i = 0; i < Observations; i++)
        {
            outcomes[i] = rng.NextBinomial(1, 1 / (1 + Math.Exp(-eta[i])));
            counts[i] = rng.NextPoisson(Math.Exp(eta[i] + 1));
        }

        _logistic = new RegressionSpec(design, Response.Bernoulli(outcomes), Link.Logit);
        _poisson = new RegressionSpec(design, Response.Poisson(counts), Link.Log);
        if (Logistic().Status != FitStatus.Success || Poisson().Status != FitStatus.Success)
        {
            throw new InvalidOperationException("Both count fits must succeed.");
        }
    }

    [Benchmark] public BinomialFit Logistic() => GeneralizedLinearModel.FitBinomial(_logistic);
    [Benchmark] public PoissonFit Poisson() => GeneralizedLinearModel.FitPoisson(_poisson);
}
