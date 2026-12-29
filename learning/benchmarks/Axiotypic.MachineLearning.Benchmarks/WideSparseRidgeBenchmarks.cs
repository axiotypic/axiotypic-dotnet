// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.MachineLearning.Benchmarks;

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
