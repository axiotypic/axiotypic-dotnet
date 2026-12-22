// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

/// <summary>Reduces a row-major matrix with many more rows than columns, as for the normal equations of a fit.</summary>
[MemoryDiagnoser]
public class TallMatrixBenchmarks
{
    private const int Columns = 32;
    private readonly double[] _square = new double[Columns * Columns];
    private double[] _matrix = [];

    [Params(100, 1_000, 200_000, 600_000)]
    public int Rows { get; set; }

    private ReadOnlyTensorSpan<double> Input => new(_matrix, [Rows, Columns]);

    [GlobalSetup]
    public void Setup()
    {
        var rng = new Pcg64Dxsm(1902);
        _matrix = new double[Rows * Columns];
        for (var i = 0; i < _matrix.Length; i++)
        {
            _matrix[i] = rng.NextDouble() - 0.5;
        }

        Gram();
        var product = (double[])_square.Clone();
        Matrix.Multiply(Input, Input, new TensorSpan<double>(_square, [Columns, Columns]), 1, 0, transposeLeft: true);
        for (var i = 0; i < product.Length; i++)
        {
            Check(_square[i], product[i]);
        }
    }

    private void Check(double expected, double actual)
    {
        if (!double.IsFinite(actual) || Math.Abs(expected - actual) > 1e-12 * Rows)
        {
            throw new InvalidOperationException("The product differs from the reference.");
        }
    }

    [Benchmark]
    public void Gram() => Matrix.Gram(Input, new TensorSpan<double>(_square, [Columns, Columns]));
}
