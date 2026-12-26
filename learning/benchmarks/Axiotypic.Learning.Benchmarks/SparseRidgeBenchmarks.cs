// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Learning.Benchmarks;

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

/// <summary>Measures a problem the size of a small collection of documents. A dense matrix would need 8 GB.</summary>
[MemoryDiagnoser]
public class WideSparseRidgeBenchmarks
{
    private const int Rows = 10_000;
    private const int Columns = 100_000;
    private const int EntriesPerRow = 100;

    private SparseMatrix<double> _features = null!;
    private double[] _targets = null!;
    private double[] _destination = null!;
    private SparseRidgeRegressionModel _model = null!;

    /// <summary>Multiplier for the sum of squared slopes.</summary>
    [Params(0.1, 1, 10)]
    public double Penalty { get; set; }

    /// <summary>Creates counts in which a few columns are common and most are rare, as words are.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var random = new Philox(42);
        var rows = new int[Rows * EntriesPerRow];
        var columns = new int[rows.Length];
        var ones = new double[rows.Length];
        _targets = new double[Rows];
        _destination = new double[Rows];
        for (var k = 0; k < rows.Length; k++)
        {
            rows[k] = k / EntriesPerRow;
            columns[k] = (int)Math.Pow(Columns, random.NextDouble());
            ones[k] = 1;
            _targets[rows[k]] += columns[k] % 5 - 2;
        }

        for (var row = 0; row < Rows; row++)
        {
            _targets[row] += random.NextDouble();
        }

        _features = SparseMatrix.FromCoordinates<double>(Rows, Columns, rows, columns, ones);
        _model = Fit();
        Console.WriteLine($"// {_features.StoredCount} entries, {_model.Iterations} iterations");
    }

    /// <summary>Fit an intercept and 100,000 slopes.</summary>
    [Benchmark]
    public SparseRidgeRegressionModel Fit() => Regressors.SparseRidge(Penalty).Fit(_features, _targets);

    /// <summary>Score every row into a reused output array.</summary>
    [Benchmark]
    public void PredictInto() => _model.PredictInto(_features, _destination);
}
