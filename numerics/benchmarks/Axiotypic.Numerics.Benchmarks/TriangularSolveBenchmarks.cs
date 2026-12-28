// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class TriangularSolveBenchmarks
{
    private const int Order = 512;
    private readonly double[] _matrix = new double[Order * Order];
    private readonly double[] _dense = new double[Order];
    private readonly double[] _sparse = new double[Order];
    private readonly double[] _output = new double[Order];

    private ReadOnlyTensorSpan<double> Upper => new(_matrix, [Order, Order]);

    [GlobalSetup]
    public void Setup()
    {
        var rng = new Pcg64Dxsm(9214);
        for (var i = 0; i < Order; i++)
        {
            _matrix[i * Order + i] = 0.5;
            for (var j = i + 1; j < Order; j++)
            {
                _matrix[i * Order + j] = 0.01 * rng.NextDouble();
            }
        }

        Array.Fill(_dense, 1);
        _sparse[0] = 1;
    }

    [Benchmark(Baseline = true)]
    public void DenseRightHandSide() => Triangular.Solve(Upper, _dense, _output, Triangle.Upper);

    [Benchmark]
    public void SparseRightHandSide() => Triangular.Solve(Upper, _sparse, _output, Triangle.Upper);
}
