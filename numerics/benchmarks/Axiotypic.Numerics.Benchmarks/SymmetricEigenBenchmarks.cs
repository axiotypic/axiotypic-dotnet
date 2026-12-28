// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

/// <summary>
/// Decomposes the Gram matrix of a design with three times as many rows as columns. With two units, half the columns are
/// a million times as large as the others, and the library uses Jacobi rotations at every order.
/// </summary>
[MemoryDiagnoser]
public class SymmetricEigenBenchmarks
{
    private double[] _covariance = [];

    [Params(8, 16, 32, 64, 128, 256)]
    public int Order { get; set; }

    [Params(1, 2)]
    public int Units { get; set; }

    private ReadOnlyTensorSpan<double> Covariance => new(_covariance, [Order, Order]);

    [GlobalSetup]
    public void Setup()
    {
        var rng = new Pcg64Dxsm(11007);
        var rows = 3 * Order;
        var data = new double[rows * Order];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = (2 * rng.NextDouble() - 1) * (Units == 2 && i % Order % 2 == 0 ? 1e6 : 1);
        }

        _covariance = new double[Order * Order];
        Matrix.Gram(new ReadOnlyTensorSpan<double>(data, [rows, Order]),
            new TensorSpan<double>(_covariance, [Order, Order]));
    }

    [Benchmark] public double[] Eigenvalues() => SymmetricEigenDecomposition.ComputeEigenvalues(Covariance);
    [Benchmark] public SymmetricEigenDecomposition Eigenpairs() => SymmetricEigenDecomposition.Create(Covariance);
}
