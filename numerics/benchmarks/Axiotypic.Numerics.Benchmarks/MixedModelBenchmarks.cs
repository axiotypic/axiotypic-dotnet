// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

// Correlated group intercepts and slopes, so each group adds two coordinates to the system.
[MemoryDiagnoser]
public class MixedModelBenchmarks
{
    private const int RowsPerGroup = 16;
    private RegressionSpec _gaussian = null!;
    private RegressionSpec _binomial = null!;
    private RegressionSpec _poisson = null!;

    [Params(12, 36)]
    public int Groups { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var rng = new Pcg64Dxsm(6151);
        var n = Groups * RowsPerGroup;
        var keys = new int[n];
        var x = new double[n];
        var eta = new double[n];
        for (var g = 0; g < Groups; g++)
        {
            var intercept = rng.NextDouble() - 0.5;
            var slope = 0.5 * (rng.NextDouble() - 0.5) + 0.3 * intercept;
            for (var r = 0; r < RowsPerGroup; r++)
            {
                var i = g * RowsPerGroup + r;
                keys[i] = g;
                x[i] = 2 * rng.NextDouble() - 1;
                eta[i] = 0.3 + 0.5 * x[i] + intercept + slope * x[i];
            }
        }

        var design = new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();
        var groups = GroupIndex.Create(Series.Create(keys, name: "group"), Enumerable.Range(0, Groups).ToArray());
        var values = new double[n];
        var successes = new int[n];
        var counts = new int[n];
        for (var i = 0; i < n; i++)
        {
            values[i] = eta[i] + 0.8 * (rng.NextDouble() - 0.5);
            successes[i] = rng.NextBinomial(10, 1 / (1 + Math.Exp(-eta[i])));
            counts[i] = rng.NextPoisson(Math.Exp(eta[i] + 1));
        }

        _gaussian = new RegressionSpec(design, Response.Gaussian(values), Link.Identity).WithVarying(groups, design);
        _binomial = new RegressionSpec(design, Response.Binomial(successes, 10), Link.Logit).WithVarying(groups, design);
        _poisson = new RegressionSpec(design, Response.Poisson(counts), Link.Log).WithVarying(groups, design);
        // Every mixed model must succeed.
        _ = Restricted();
        _ = Maximum();
        _ = Binomial();
        _ = Poisson();
    }

    [Benchmark]
    public MixedModelFit Restricted() =>
        GeneralizedLinearMixedModel.Fit(_gaussian, MixedModelMethod.RestrictedMaximumLikelihood).GetFitOrThrow();

    [Benchmark]
    public MixedModelFit Maximum() =>
        GeneralizedLinearMixedModel.Fit(_gaussian, MixedModelMethod.MaximumLikelihood).GetFitOrThrow();

    [Benchmark] public MixedModelFit Binomial() => GeneralizedLinearMixedModel.Fit(_binomial).GetFitOrThrow();
    [Benchmark] public MixedModelFit Poisson() => GeneralizedLinearMixedModel.Fit(_poisson).GetFitOrThrow();
}
