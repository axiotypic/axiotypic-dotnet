// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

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
