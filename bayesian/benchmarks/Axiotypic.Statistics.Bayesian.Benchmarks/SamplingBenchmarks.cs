// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Distributions;
using BenchmarkDotNet.Attributes;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian.Benchmarks;

/// <summary>A NUTS run of a logistic regression with 11 coefficients, for several worker limits.</summary>
/// <remarks>Every limit gives the same draws, so the runs do the same work.</remarks>
[MemoryDiagnoser]
public class SamplingBenchmarks
{
    private CompiledModel _model = null!;

    /// <summary>Independent chains.</summary>
    [Params(1, 4)]
    public int Chains { get; set; }

    /// <summary>Rows of data.</summary>
    [Params(4096, 16_000)]
    public int Rows { get; set; }

    /// <summary>The worker limit. Chains take the workers first, and blocks of rows use those that are left.</summary>
    [Params(1, 2, 4)]
    public int Workers { get; set; }

    /// <summary>Draws the data from the model, with coefficients of 0.3 and −0.3 in turn.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Coefficients = 11;
        var random = new Philox(3);
        var design = new double[Rows * Coefficients];
        var hits = new double[Rows];
        for (var i = 0; i < Rows; i++)
        {
            var eta = 0.0;
            for (var j = 0; j < Coefficients; j++)
            {
                var x = j == 0 ? 1 : NormalDistribution.Standard.Sample(random);
                design[(i * Coefficients) + j] = x;
                eta += x * (j % 2 == 0 ? 0.3 : -0.3);
            }

            hits[i] = random.NextDouble() < 1 / (1 + Math.Exp(-eta)) ? 1 : 0;
        }

        var model = new Model();
        var beta = model.Parameter("beta", new Normal(0, 2), new Dimension("coefficient", Coefficients));
        var predictor = Dot(new ReadOnlyTensorSpan<double>(design, [Rows, Coefficients]), beta);
        var y = Expr.Constant(hits);
        model.AddLogDensity(Sum((y * LogLogistic(predictor)) + ((1 - y) * Log1mLogistic(predictor))));
        _model = model.Compile();
    }

    /// <summary>100 warm-up transitions and 100 draws for each chain.</summary>
    [Benchmark]
    public NutsSample Sample() => NutsSampler.Sample(_model,
        new NutsOptions(3) { Chains = Chains, Warmup = 100, Draws = 100, MaxDegreeOfParallelism = Workers });
}
