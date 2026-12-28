// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Statistics.Bayesian.Benchmarks;

/// <summary>Weighted summaries, grouped scores and Gaussian process predictions on fixed data.</summary>
[MemoryDiagnoser]
public class PosteriorBenchmarks
{
    private UpdatedPosterior _weighted = null!;
    private VariableDraws _variable = null!;
    private PointwiseLogLikelihood _scores = null!;
    private int[] _groups = null!;
    private int[] _irregular = null!;
    private int[] _pairs = null!;
    private ConditionedGaussianProcess _process = null!;
    private double[] _training = null!;
    private double[] _newInputs = null!;

    [GlobalSetup]
    public void Setup()
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        _weighted = model.SamplePrior(4096, 42).Reweight(draw => draw["x"] / 2);
        _variable = _weighted["x"];

        model.Observe("z", new Normal(x, 1), new double[100]);
        var fit = model.Sample(new NutsOptions(42) { Chains = 1, Warmup = 20, Draws = 100, MaxDepth = 2 });
        _scores = model.LogLikelihood(fit, "z");
        _groups = Enumerable.Range(0, 100).Select(i => i % 10).ToArray();
        _pairs = Enumerable.Range(0, 100).Select(i => i % 50).ToArray();
        var random = new Philox(42);
        _irregular = Enumerable.Range(0, 100).Select(_ => random.NextInt32(0, 10)).ToArray();

        _training = Enumerable.Range(0, 64).Select(i => i / 64.0).ToArray();
        _newInputs = Array.ConvertAll(_training, value => value + 0.001);
        _process = GaussianProcess.Condition(_training, _training, 0.05, 1, 0.1);
    }

    [Benchmark]
    public IReadOnlyList<ElementSummary> WeightedSummary() => _weighted.Summary();

    [Benchmark]
    public double WeightedProbability() => _variable.Probability(value => value > 0);

    [Benchmark]
    public double RareWeightedEvent() => _variable.Probability(value => value > 3);

    [Benchmark]
    public double RareWeightedDrawEvent() => _weighted.Probability(draw => draw["x"] > 3);

    [Benchmark]
    public double CertainWeightedEvent() => _variable.Probability(_ => true);

    [Benchmark]
    public PointwiseLogLikelihood GroupScores() => _scores.ByGroup(_groups);

    [Benchmark]
    public PointwiseLogLikelihood IrregularGroupScores() => _scores.ByGroup(_irregular);

    [Benchmark]
    public PointwiseLogLikelihood PairedScores() => _scores.ByGroup(_pairs);

    [Benchmark]
    public GaussianProcessPrediction TrainingPoints() => _process.PredictLatent(_training);

    [Benchmark]
    public GaussianProcessPrediction NewPoints() => _process.PredictLatent(_newInputs);

    [Benchmark]
    public GaussianProcessPrediction JointTrainingPoints() => _process.PredictJointLatent(_training);

    [Benchmark]
    public GaussianProcessPrediction JointNewPoints() => _process.PredictJointLatent(_newInputs);
}
