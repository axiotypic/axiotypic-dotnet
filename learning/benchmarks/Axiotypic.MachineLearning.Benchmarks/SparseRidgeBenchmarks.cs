// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.MachineLearning.Benchmarks;

/// <summary>Compares ridge fits of the same data stored as a sparse matrix and as a dense tensor.</summary>
[MemoryDiagnoser]
public class SparseRidgeBenchmarks
{
    private const int Rows = 2000;

    private Tensor<double> _dense = null!;
    private SparseMatrix<double> _sparse = null!;
    private double[] _targets = null!;

    /// <summary>Number of features.</summary>
    [Params(50, 500)]
    public int Columns { get; set; }

    /// <summary>Percentage of features that are not zero.</summary>
    [Params(1, 10, 100)]
    public int Percent { get; set; }

    /// <summary>Creates a reproducible problem and checks that both fits agree.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var random = new Philox(42);
        var data = new double[Rows * Columns];
        _targets = new double[Rows];
        for (var i = 0; i < data.Length; i++)
        {
            if (100 * random.NextDouble() < Percent)
            {
                data[i] = 1 + random.NextDouble();
                _targets[i / Columns] += (i % Columns % 5 - 2) * data[i];
            }
        }

        for (var row = 0; row < Rows; row++)
        {
            _targets[row] += random.NextDouble();
        }

        _dense = Tensor.Create(data, [Rows, Columns]);
        _sparse = SparseMatrix.FromDense(_dense.AsReadOnlyTensorSpan());
        if (!(TensorPrimitives.Distance(Dense().Slopes, Sparse().Slopes) <= 1e-6))
        {
            throw new InvalidOperationException("The sparse and dense fits differ.");
        }
    }

    /// <summary>Fit the dense tensor with augmented QR.</summary>
    [Benchmark(Baseline = true)]
    public RidgeRegressionModel Dense() => Regressors.Ridge(1).Fit(_dense, _targets);

    /// <summary>Fit the sparse matrix with conjugate gradients.</summary>
    [Benchmark]
    public SparseRidgeRegressionModel Sparse() => Regressors.SparseRidge(1).Fit(_sparse, _targets);
}
