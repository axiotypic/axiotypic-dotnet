// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

// A treatment randomized within sites, with optional site-level nuisance predictors. Rows in a site
// share their reduced predictors, so both schemes permute within sites. One thread keeps timings stable.
[MemoryDiagnoser]
public class RegressionPermutationBenchmarks
{
    private const int Sites = 20;
    private const int Permutations = 199;
    private int[] _blocks = [];
    private RegressionSpec _gaussian = null!;
    private RegressionSpec _logistic = null!;
    private RegressionFit _linear = null!;
    private RegressionFit _reducedLogistic = null!;

    [Params(200, 1000)]
    public int Observations { get; set; }

    [Params(0, 4)]
    public int Nuisance { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var rng = new Pcg64Dxsm(2719);
        var site = new double[Sites * Nuisance];
        for (var s = 0; s < Sites; s++)
        {
            for (var k = 0; k < Nuisance; k++)
            {
                site[s * Nuisance + k] = 2 * rng.NextDouble() - 1;
            }
        }

        _blocks = new int[Observations];
        var treatment = new double[Observations];
        var eta = new double[Observations];
        var columns = new double[Nuisance][];
        for (var k = 0; k < Nuisance; k++)
        {
            columns[k] = new double[Observations];
        }

        for (var i = 0; i < Observations; i++)
        {
            var s = i % Sites;
            _blocks[i] = s;
            treatment[i] = rng.NextDouble();
            eta[i] = 0.2 + 0.3 * treatment[i];
            for (var k = 0; k < Nuisance; k++)
            {
                columns[k][i] = site[s * Nuisance + k];
                eta[i] += site[s * Nuisance + k] / (k + 1);
            }
        }

        var builder = new DesignMatrixBuilder().Intercept();
        for (var k = 0; k < Nuisance; k++)
        {
            builder.Continuous($"z{k}", columns[k]);
        }

        var design = builder.Continuous("treatment", treatment).Build();
        var values = new double[Observations];
        var outcomes = new int[Observations];
        for (var i = 0; i < Observations; i++)
        {
            values[i] = eta[i] + rng.NextDouble() - 0.5;
            outcomes[i] = rng.NextBinomial(1, 1 / (1 + Math.Exp(-eta[i])));
        }

        var term = design.Schema.Term("treatment");
        _gaussian = new RegressionSpec(design, Response.Gaussian(values), Link.Identity);
        _logistic = new RegressionSpec(design, Response.Bernoulli(outcomes), Link.Logit);
        _linear = GeneralizedLinearModel.Fit(_gaussian.Without(term)).GetFitOrThrow();
        _reducedLogistic = GeneralizedLinearModel.Fit(_logistic.Without(term)).GetFitOrThrow();
        if (Exchangeable().Failed + FreedmanLane().Failed + Score().Failed != 0)
        {
            throw new InvalidOperationException("Every permuted comparison must be defined.");
        }
    }

    [Benchmark]
    public RegressionPermutationTest Exchangeable() => RegressionPermutationTest.Compare(_linear, _gaussian,
        Permutations, 31, _blocks, maxDegreeOfParallelism: 1);

    [Benchmark]
    public RegressionPermutationTest FreedmanLane() => RegressionPermutationTest.Compare(_linear, _gaussian,
        Permutations, 31, _blocks, PermutationScheme.FreedmanLane, maxDegreeOfParallelism: 1);

    [Benchmark]
    public RegressionPermutationTest Score() => RegressionPermutationTest.Compare(_reducedLogistic, _logistic,
        Permutations, 31, _blocks, maxDegreeOfParallelism: 1);
}
