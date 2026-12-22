// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class DenseSolveBenchmarks
{
    private const int Order = 128;
    private readonly double[] _matrix = new double[Order * Order];
    private readonly double[] _column = new double[Order];
    private double[] _lower = [];
    private double[] _rhs = [];
    private double[] _output = [];
    private double[] _gram = [];
    private CholeskyFactorization _factor = null!;
    private LuFactorization _lu = null!;
    private QrFactorization _qr = null!;

    [Params(1, 16, 128)]
    public int Count { get; set; }

    private ReadOnlyTensorSpan<double> Inputs => new(_rhs, [Order, Count]);
    private TensorSpan<double> Outputs => new(_output, [Order, Count]);
    private TensorSpan<double> Square => new(_gram, [Count, Count]);

    [GlobalSetup]
    public void Setup()
    {
        // A = I + 11ᵀ. Its determinant is n + 1 and its inverse is I − 11ᵀ/(n + 1).
        Array.Fill(_matrix, 1);
        for (var i = 0; i < Order; i++)
        {
            _matrix[i * Order + i] = 2;
        }

        var rng = new Pcg64Dxsm(1901);
        _rhs = new double[Order * Count];
        _output = new double[_rhs.Length];
        _gram = new double[Count * Count];
        for (var i = 0; i < _rhs.Length; i++)
        {
            _rhs[i] = rng.NextDouble() - 0.5;
        }

        var matrix = new ReadOnlyTensorSpan<double>(_matrix, [Order, Order]);
        _factor = CholeskyFactorization.Create(matrix);
        _lower = _factor.GetL();
        _lu = LuFactorization.Create(matrix);
        _qr = QrFactorization.Create(matrix, pivotColumns: true);
        Check(Math.Log(Order + 1), LogDeterminant());
        foreach (var solve in new Action[] { Cholesky, Lu, Qr })
        {
            Array.Fill(_output, double.NaN);
            solve();
            for (var j = 0; j < Count; j++)
            {
                var sum = 0.0;
                for (var i = 0; i < Order; i++)
                {
                    sum += _rhs[i * Count + j];
                }

                for (var i = 0; i < Order; i++)
                {
                    Check(_rhs[i * Count + j] - sum / (Order + 1), _output[i * Count + j]);
                }
            }
        }

        LowerColumns();
        var expected = (double[])_output.Clone();
        foreach (var solve in new Action[] { LowerBatch, TriangularBatch })
        {
            Array.Fill(_output, double.NaN);
            solve();
            for (var i = 0; i < _output.Length; i++)
            {
                Check(expected[i], _output[i]);
            }
        }

        Gram();
        var product = (double[])_gram.Clone();
        Matrix.SymmetricRankK(Inputs, Square, -1, 1);
        for (var i = 0; i < _gram.Length; i++)
        {
            Check(0, _gram[i]);
        }

        Matrix.Multiply(Inputs, Inputs, Square, 1, 0, transposeLeft: true);
        for (var i = 0; i < _gram.Length; i++)
        {
            Check(product[i], _gram[i]);
        }
    }

    private static void Check(double expected, double actual)
    {
        if (!double.IsFinite(actual) || Math.Abs(expected - actual) > 2e-12)
        {
            throw new InvalidOperationException("The dense operation failed its setup check.");
        }
    }

    [Benchmark]
    public void LowerColumns()
    {
        for (var j = 0; j < Count; j++)
        {
            for (var i = 0; i < Order; i++)
            {
                _column[i] = _rhs[i * Count + j];
            }

            _factor.SolveLower(_column, _column);
            for (var i = 0; i < Order; i++)
            {
                _output[i * Count + j] = _column[i];
            }
        }
    }

    [Benchmark] public void LowerBatch() => _factor.SolveLowerMany(Inputs, Outputs);
    [Benchmark] public void Cholesky() => _factor.SolveMany(Inputs, Outputs);
    [Benchmark] public void Lu() => _lu.SolveMany(Inputs, Outputs);
    [Benchmark] public void Qr() => _qr.SolveMany(Inputs, Outputs);
    [Benchmark] public void Gram() => Matrix.Gram(Inputs, Square);
    [Benchmark] public void RankUpdate() => Matrix.SymmetricRankK(Inputs, Square, 1, -1);
    [Benchmark] public double LogDeterminant() => _factor.LogDeterminant();
    [Benchmark]
    public void MatrixVector() =>
        Matrix.MultiplyVector(Inputs, _rhs.AsSpan(0, Count), _column);

    [Benchmark]
    public void TriangularBatch() =>
        Triangular.SolveMany(new ReadOnlyTensorSpan<double>(_lower, [Order, Order]), Inputs, Outputs, Triangle.Lower);
}
