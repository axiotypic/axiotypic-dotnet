// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class LinearAlgebraBenchmarks
{
    private double[] _data = [];
    private double[] _positiveDefinite = [];
    private double[] _vector = [];
    private double[] _output = [];
    private QrFactorization _qr = null!;
    private LuFactorization _lu = null!;
    private CholeskyFactorization _cholesky = null!;

    [Params(16, 64)]
    public int Order { get; set; }

    private ReadOnlyTensorSpan<double> Tall => new(_data, [4 * Order, Order]);
    private ReadOnlyTensorSpan<double> Square => new(_data.AsSpan(0, Order * Order), [Order, Order]);
    private ReadOnlyTensorSpan<double> Symmetric => new(_positiveDefinite, [Order, Order]);

    [GlobalSetup]
    public void Setup()
    {
        var rng = new Pcg64Dxsm(9214);
        _data = new double[4 * Order * Order];
        for (var i = 0; i < _data.Length; i++)
        {
            _data[i] = 2 * rng.NextDouble() - 1;
        }

        _positiveDefinite = new double[Order * Order];
        for (var i = 0; i < Order; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                var value = i == j ? Order : _data[i * Order + j];
                _positiveDefinite[i * Order + j] = _positiveDefinite[j * Order + i] = value;
            }
        }

        _vector = new double[4 * Order];
        _output = new double[_vector.Length];
        for (var i = 0; i < _vector.Length; i++)
        {
            _vector[i] = rng.NextDouble();
        }

        _qr = QrFactorization.Create(Tall);
        _lu = LuFactorization.Create(Square);
        _cholesky = CholeskyFactorization.Create(Symmetric);
    }

    [Benchmark] public QrFactorization QrSquare() => QrFactorization.Create(Square);
    [Benchmark] public QrFactorization QrTall() => QrFactorization.Create(Tall);
    [Benchmark] public QrFactorization QrTallPivoted() => QrFactorization.Create(Tall, pivotColumns: true);
    [Benchmark] public void ApplyQTranspose() => _qr.ApplyQ(_vector, _output, transpose: true);
    [Benchmark] public void SolveQrTall() => _qr.Solve(_vector, _output);
    [Benchmark] public LuFactorization Lu() => LuFactorization.Create(Square);
    [Benchmark] public void SolveLu() => _lu.Solve(_vector.AsSpan(0, Order), _output);
    [Benchmark] public CholeskyFactorization Cholesky() => CholeskyFactorization.Create(Symmetric);
    [Benchmark] public void SolveCholesky() => _cholesky.Solve(_vector.AsSpan(0, Order), _output);
    [Benchmark] public void SolveLower() => Triangular.Solve(Symmetric, _vector.AsSpan(0, Order), _output, Triangle.Lower);
}
