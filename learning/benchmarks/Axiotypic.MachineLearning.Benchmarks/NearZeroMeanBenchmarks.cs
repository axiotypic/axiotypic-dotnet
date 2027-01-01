// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.MachineLearning.GaussianProcesses;
using Axiotypic.Statistics.GaussianProcesses;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.MachineLearning.Benchmarks;

/// <summary>Exact GP prediction with ordinary noise at one point whose mean is so close to zero that it is refined.</summary>
[MemoryDiagnoser]
public class NearZeroMeanBenchmarks
{
    private readonly ExactGaussianProcessRegressor _plan =
        GaussianProcessRegressors.Exact(Kernels.SquaredExponential(variance: 1, lengthScale: 0.2), noiseVariance: 0.01);
    private readonly Tensor<double> _ordinary = Tensor.Create([0.25], [1, 1]);
    private readonly Tensor<double> _nearZero = Tensor.Create([1e-9], [1, 1]);
    private Tensor<double> _features = null!;
    private double[] _targets = null!;
    private ExactGaussianProcessModel _model = null!;

    /// <summary>Size of the square training covariance.</summary>
    [Params(32, 100)]
    public int Rows { get; set; }

    /// <summary>Creates a sine curve on both sides of zero and a model that has already refined one mean.</summary>
    [GlobalSetup]
    public void Setup()
    {
        // The curve is odd, f(-x) = -f(x), so the mean is zero at zero and tiny beside it.
        var inputs = Enumerable.Range(0, Rows).Select(i => (2 * i + 1 - Rows) / (double)Rows).ToArray();
        _features = Tensor.Create(inputs, [Rows, 1]);
        _targets = inputs.Select(x => Math.Sin(2 * Math.PI * x)).ToArray();
        _model = Fit();
        _ = _model.Predict(_nearZero);
    }

    /// <summary>Fit without predicting, to subtract from the first prediction.</summary>
    [Benchmark]
    public ExactGaussianProcessModel Fit() => _plan.Fit(_features, _targets);

    /// <summary>Predict a mean near one, which needs no refinement.</summary>
    [Benchmark]
    public double[] PredictOrdinaryMean() => _model.Predict(_ordinary);

    /// <summary>Fit and predict once, which evaluates each training covariance at high precision.</summary>
    [Benchmark]
    public double[] FitAndPredictNearZero() => Fit().Predict(_nearZero);

    /// <summary>Predict again from the covariances that the model has kept.</summary>
    [Benchmark]
    public double[] PredictNearZero() => _model.Predict(_nearZero);
}
