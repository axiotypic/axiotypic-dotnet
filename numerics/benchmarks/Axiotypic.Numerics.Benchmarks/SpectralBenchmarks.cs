// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class SpectralBenchmarks
{
    private double[] _design = [];
    private double[] _deficient = [];
    private double[] _symmetric = [];
    private double[] _response = [];
    private double[] _destination = [];
    private SvdFactorization _svd = null!;
    private QrFactorization _qr = null!;

    [Params(8, 32)]
    public int Order { get; set; }

    private int Rows => 4 * Order;
    private ReadOnlyTensorSpan<double> Tall => new(_design, [Rows, Order]);
    private ReadOnlyTensorSpan<double> Wide => new(_design, [Order, Rows], [1, Order]);
    private ReadOnlyTensorSpan<double> Deficient => new(_deficient, [Rows, Order]);
    private ReadOnlyTensorSpan<double> Symmetric => new(_symmetric, [Order, Order]);

    [GlobalSetup]
    public void Setup()
    {
        var rng = new Pcg64Dxsm(11003);
        _design = new double[Rows * Order];
        _symmetric = new double[Order * Order];
        _response = new double[Rows];
        _destination = new double[Order];
        for (var i = 0; i < Rows; i++)
        {
            _response[i] = 2 * rng.NextDouble() - 1;
            for (var j = 0; j < Order; j++)
            {
                _design[i * Order + j] = 2 * rng.NextDouble() - 1;
            }
        }

        for (var i = 0; i < Order; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                _symmetric[i * Order + j] = _symmetric[j * Order + i] = 2 * rng.NextDouble() - 1;
            }
        }

        _deficient = (double[])_design.Clone();
        for (var i = 0; i < Rows; i++)
        {
            _deficient[i * Order + Order - 1] = _design[i * Order];
        }

        _svd = SvdFactorization.Create(Tall);
        _qr = QrFactorization.Create(Tall, pivotColumns: true);
    }

    [Benchmark] public double[] SingularValues() => SvdFactorization.ComputeSingularValues(Tall);
    [Benchmark] public SvdFactorization TallSvd() => SvdFactorization.Create(Tall);
    [Benchmark] public SvdFactorization WideSvd() => SvdFactorization.Create(Wide);
    [Benchmark] public double[] Eigenvalues() => SymmetricEigenDecomposition.ComputeEigenvalues(Symmetric);
    [Benchmark] public SymmetricEigenDecomposition Eigenpairs() => SymmetricEigenDecomposition.Create(Symmetric);
    [Benchmark] public LeastSquaresResult QrFit() => LeastSquares.Solve(Tall, _response);
    [Benchmark] public LeastSquaresResult SvdFit() => LeastSquares.SolveMinimumNorm(Tall, _response);
    [Benchmark] public LeastSquaresResult DeficientFit() => LeastSquares.SolveMinimumNorm(Deficient, _response);
    [Benchmark] public void ReuseQr() => _qr.Solve(_response, _destination);
    [Benchmark] public void ReuseSvd() => _svd.Solve(_response, _destination);
    [Benchmark] public NumericMatrix<double> PseudoInverse() => _svd.GetPseudoInverse();
}
