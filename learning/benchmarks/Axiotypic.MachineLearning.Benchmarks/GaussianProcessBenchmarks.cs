// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.MachineLearning.GaussianProcesses;
using Axiotypic.Statistics.GaussianProcesses;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.MachineLearning.Benchmarks;

/// <summary>Exact GP training and repeated prediction at 64 points.</summary>
[MemoryDiagnoser]
public class GaussianProcessBenchmarks
{
    private readonly ExactGaussianProcessRegressor _plan =
        GaussianProcessRegressors.Exact(Kernels.SquaredExponential(variance: 1, lengthScale: 0.2), noiseVariance: 0.01);
    private readonly FitOptions _options = new() { Seed = 42 };
    private readonly double[] _destination = new double[64];
    private Tensor<double> _features = null!;
    private double[] _targets = null!;
    private Tensor<double> _query = null!;
    private ExactGaussianProcessModel _model = null!;

    /// <summary>Size of the square training covariance.</summary>
    [Params(32, 256)]
    public int Rows { get; set; }

    /// <summary>Creates a uniformly sampled sine curve and a separate grid for prediction.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var inputs = Enumerable.Range(0, Rows).Select(i => (double)i / Rows).ToArray();
        _features = Tensor.Create(inputs, [Rows, 1]);
        _targets = inputs.Select(x => Math.Sin(2 * Math.PI * x)).ToArray();
        var grid = Enumerable.Range(0, _destination.Length).Select(i => (i + 0.5) / _destination.Length).ToArray();
        _query = Tensor.Create(grid, [grid.Length, 1]);
        _model = Fit();
    }

    /// <summary>Build the covariance matrix, factorize and solve for the weights.</summary>
    [Benchmark]
    public ExactGaussianProcessModel Fit() => _plan.Fit(_features, _targets, _options);

    /// <summary>Evaluate the posterior means into a reused buffer.</summary>
    [Benchmark]
    public void PredictInto() => _model.PredictInto(_query.AsReadOnlyTensorSpan(), _destination);

    /// <summary>Evaluate means and latent variances using the cached factor.</summary>
    [Benchmark]
    public GaussianMarginals PredictLatent() => _model.PredictLatent(_query);
}
