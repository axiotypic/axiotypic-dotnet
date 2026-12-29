// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.MachineLearning.Benchmarks;

/// <summary>Measures training separately from repeated scoring of the same dense batch.</summary>
[MemoryDiagnoser]
public class RegressionBenchmarks
{
    private readonly RegressionPipeline<RidgeRegressionModel> _plan =
        Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(3));
    private readonly FitOptions _options = new() { Seed = 42 };
    private Tensor<double> _features = null!;
    private double[] _targets = null!;
    private double[] _destination = null!;
    private FittedPipeline<RidgeRegressionModel> _model = null!;

    /// <summary>Number of observations in the batch.</summary>
    [Params(32, 1024)]
    public int Rows { get; set; }

    /// <summary>Creates a reproducible eight-column regression problem and a model for scoring.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Width = 8;
        var random = new Philox(42);
        var data = new double[Rows * Width];
        _targets = new double[Rows];
        _destination = new double[Rows];
        for (var row = 0; row < Rows; row++)
        {
            for (var column = 0; column < Width; column++)
            {
                var value = random.NextDouble();
                data[(row * Width) + column] = value;
                _targets[row] += (column + 1) * value;
            }
        }

        _features = Tensor.Create(data, [Rows, Width]);
        _model = FitPipeline();
    }

    /// <summary>Learn column locations and scales.</summary>
    [Benchmark]
    public FittedStandardizer FitStandardizer() => Transforms.Standardize().Fit(_features);

    /// <summary>Fit the augmented QR model on raw features.</summary>
    [Benchmark]
    public RidgeRegressionModel FitRidge() => Regressors.Ridge(3).Fit(_features, _targets, _options);

    /// <summary>Fit standardization and ridge together.</summary>
    [Benchmark]
    public FittedPipeline<RidgeRegressionModel> FitPipeline() => _plan.Fit(_features, _targets, _options);

    /// <summary>Score the original batch and allocate an output array.</summary>
    [Benchmark]
    public double[] Predict() => _model.Predict(_features);

    /// <summary>Score the original batch into a reused output array.</summary>
    [Benchmark]
    public void PredictInto() => _model.PredictInto(_features.AsReadOnlyTensorSpan(), _destination);
}
