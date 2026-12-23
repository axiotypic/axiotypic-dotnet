// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

/// <summary>
/// Multiplies a row-major matrix with many more rows than columns, as for the normal equations of a fit.
/// The products with three and seven columns include columns that do not fill a vector.
/// </summary>
[MemoryDiagnoser]
public class TallMatrixBenchmarks
{
    private const int Columns = 32;
    private readonly double[] _square = new double[Columns * Columns];
    private readonly double[] _narrow = new double[Columns * 7];
    private double[] _matrix = [];
    private double[] _column = [];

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

        _column = new double[Rows];
        for (var i = 0; i < Rows; i++)
        {
            _column[i] = _matrix[i * Columns];
        }

        // The leading columns of the input are also the right operand.
        ThreeColumns();
        CheckNarrow(3);
        SevenColumns();
        CheckNarrow(7);
        Vector();
        CheckNarrow(1);
    }

    private void CheckNarrow(int columns)
    {
        for (var i = 0; i < Columns; i++)
        {
            for (var j = 0; j < columns; j++)
            {
                Check(_square[i * Columns + j], _narrow[i * columns + j]);
            }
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

    [Benchmark]
    public void ThreeColumns() => MultiplyNarrow(3);

    [Benchmark]
    public void SevenColumns() => MultiplyNarrow(7);

    [Benchmark]
    public void Vector() => Matrix.MultiplyVector(Input, _column, _narrow, 1, 0, transpose: true);

    private void MultiplyNarrow(int columns)
        => Matrix.Multiply(Input, new ReadOnlyTensorSpan<double>(_matrix, [Rows, columns], [Columns, 1]),
            new TensorSpan<double>(_narrow, [Columns, columns]), 1, 0, transposeLeft: true);
}
