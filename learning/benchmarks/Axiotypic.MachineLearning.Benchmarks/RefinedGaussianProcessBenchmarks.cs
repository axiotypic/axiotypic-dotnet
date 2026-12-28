// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.MachineLearning.GaussianProcesses;
using Axiotypic.Statistics.GaussianProcesses;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.MachineLearning.Benchmarks;

/// <summary>
/// Exact GP prediction at 10 points with so little noise that every variance is refined at high precision.
/// </summary>
[MemoryDiagnoser]
public class RefinedGaussianProcessBenchmarks
{
    private readonly ExactGaussianProcessRegressor _plan =
        GaussianProcessRegressors.Exact(Kernels.SquaredExponential(variance: 1, lengthScale: 0.2), noiseVariance: 1e-7);
    private readonly FitOptions _options = new() { Seed = 42 };
    private Tensor<double> _features = null!;
    private double[] _targets = null!;
    private Tensor<double> _query = null!;
    private ExactGaussianProcessModel _model = null!;

    /// <summary>Size of the square training covariance.</summary>
    [Params(32, 100)]
    public int Rows { get; set; }

    /// <summary>Creates a uniformly sampled sine curve and a model that has already predicted once.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var inputs = Enumerable.Range(0, Rows).Select(i => (double)i / Rows).ToArray();
        _features = Tensor.Create(inputs, [Rows, 1]);
        _targets = inputs.Select(x => Math.Sin(2 * Math.PI * x)).ToArray();
        _query = Tensor.Create(Enumerable.Range(0, 10).Select(i => (i + 0.5) / 10).ToArray(), [10, 1]);
        _model = Fit();
        _ = _model.PredictLatent(_query);
    }

    /// <summary>Fit without predicting, to subtract from the first prediction.</summary>
    [Benchmark]
    public ExactGaussianProcessModel Fit() => _plan.Fit(_features, _targets, _options);

    /// <summary>Fit and predict once, which evaluates each training covariance at high precision.</summary>
    [Benchmark]
    public GaussianMarginals FitAndPredictLatent() => Fit().PredictLatent(_query);

    /// <summary>Predict again from the covariances that the model has kept.</summary>
    [Benchmark]
    public GaussianMarginals PredictLatent() => _model.PredictLatent(_query);

    /// <summary>Predict the covariances between the points as well.</summary>
    [Benchmark]
    public JointGaussianPrediction PredictJointLatent() => _model.PredictJointLatent(_query);
}
