// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics.Distributions;
using Axiotypic.Numerics.Regression;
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

// An intercept for each person, with five yes/no answers or counts from each.
[MemoryDiagnoser]
public class MixedQuadratureBenchmarks
{
    private const int People = 500;
    private const int RowsPerPerson = 5;
    private RegressionSpec _binary = null!;
    private RegressionSpec _poisson = null!;

    // One node is the Laplace approximation.
    [Params(1, 5, 25, 50)]
    public int Nodes { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var rng = new Pcg64Dxsm(6151);
        var n = People * RowsPerPerson;
        var keys = new int[n];
        var x = new double[n];
        var answers = new int[n];
        var counts = new int[n];
        for (var person = 0; person < People; person++)
        {
            var effect = NormalDistribution.Standard.Sample(rng);
            for (var r = 0; r < RowsPerPerson; r++)
            {
                var i = person * RowsPerPerson + r;
                keys[i] = person;
                x[i] = 2 * rng.NextDouble() - 1;
                var eta = 0.3 + 0.5 * x[i] + effect;
                answers[i] = rng.NextBinomial(1, 1 / (1 + Math.Exp(-eta)));
                counts[i] = rng.NextPoisson(Math.Exp(eta));
            }
        }

        var design = new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();
        var intercept = new DesignMatrixBuilder(n).Intercept().Build();
        var people = GroupIndex.Create(Series.Create(keys, name: "person"), Enumerable.Range(0, People).ToArray());
        _binary = new RegressionSpec(design, Response.Binomial(answers, 1), Link.Logit).WithVarying(people, intercept);
        _poisson = new RegressionSpec(design, Response.Poisson(counts), Link.Log).WithVarying(people, intercept);
        // Every mixed model must succeed.
        _ = Binary();
        _ = Poisson();
    }

    [Benchmark] public MixedModelFit Binary() => Fit(_binary);
    [Benchmark] public MixedModelFit Poisson() => Fit(_poisson);

    private MixedModelFit Fit(RegressionSpec spec) => (Nodes == 1
        ? GeneralizedLinearMixedModel.Fit(spec)
        : GeneralizedLinearMixedModel.Fit(spec, MixedModelMethod.AdaptiveQuadrature, quadratureOrder: Nodes)).GetFitOrThrow();
}
