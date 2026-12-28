// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

/// <summary>Compare products of the same matrix stored as compressed rows and as a tensor.</summary>
[MemoryDiagnoser]
public class SparseProductBenchmarks
{
    private const int Rows = 2000;
    private const int Columns = 2000;

    private SparseMatrix<double> _sparse = null!;
    private double[] _dense = [];
    private double[] _right = [];
    private double[] _output = [];

    /// <summary>Gets or sets the percentage of entries that are not zero.</summary>
    [Params(1, 10, 50)]
    public int Percent { get; set; }

    [Params(false, true)]
    public bool Transpose { get; set; }

    /// <summary>Gets or sets the columns of the right operand. Zero multiplies a vector.</summary>
    [Params(0, 4, 32)]
    public int Width { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var random = new Pcg64Dxsm(2612);
        _dense = new double[Rows * Columns];
        for (var i = 0; i < _dense.Length; i++)
        {
            _dense[i] = 100 * random.NextDouble() < Percent ? 2 * random.NextDouble() - 1 : 0;
        }

        _sparse = SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(_dense, [Rows, Columns]));
        _right = new double[Rows * Math.Max(Width, 1)];
        for (var i = 0; i < _right.Length; i++)
        {
            _right[i] = 2 * random.NextDouble() - 1;
        }

        _output = new double[_right.Length];
        Dense();
        var expected = (double[])_output.Clone();
        Array.Fill(_output, double.NaN);
        Sparse();
        for (var i = 0; i < expected.Length; i++)
        {
            if (!(Math.Abs(_output[i] - expected[i]) <= 1e-12))
            {
                throw new InvalidOperationException("The sparse and dense products differ.");
            }
        }
    }

    [Benchmark(Baseline = true)]
    public void Dense()
    {
        var matrix = new ReadOnlyTensorSpan<double>(_dense, [Rows, Columns]);
        if (Width == 0)
        {
            Matrix.MultiplyVector(matrix, _right, _output, 1, 0, Transpose);
        }
        else
        {
            Matrix.Multiply(matrix, new ReadOnlyTensorSpan<double>(_right, [Rows, Width]),
                new TensorSpan<double>(_output, [Rows, Width]), 1, 0, Transpose);
        }
    }

    [Benchmark]
    public void Sparse()
    {
        if (Width == 0)
        {
            Matrix.MultiplyVector(_sparse, _right, _output, 1, 0, Transpose);
        }
        else
        {
            Matrix.Multiply(_sparse, new ReadOnlyTensorSpan<double>(_right, [Rows, Width]),
                new TensorSpan<double>(_output, [Rows, Width]), 1, 0, Transpose);
        }
    }
}
