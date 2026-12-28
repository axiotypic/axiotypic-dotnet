// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

/// <summary>Factors covariance matrices with entries exp(-|i - j| / n), plus 0.01 on the diagonal.</summary>
[MemoryDiagnoser]
public class CholeskyBenchmarks
{
    private double[] _matrix = [];

    [Params(16, 64, 256, 1024, 2048)]
    public int Order { get; set; }

    private ReadOnlyTensorSpan<double> Matrix => new(_matrix, [Order, Order]);

    [GlobalSetup]
    public void Setup()
    {
        _matrix = new double[Order * Order];
        for (var i = 0; i < Order; i++)
        {
            for (var j = 0; j < Order; j++)
            {
                _matrix[i * Order + j] = Math.Exp(-Math.Abs(i - j) / (double)Order) + (i == j ? 0.01 : 0);
            }
        }

        // The solution for the row sums of the matrix is a vector of ones.
        var sums = new double[Order];
        for (var i = 0; i < Order; i++)
        {
            foreach (var value in _matrix.AsSpan(i * Order, Order))
            {
                sums[i] += value;
            }
        }

        Check(Create(), sums);
        var (factor, permutation) = CreatePivoted();
        Check(factor, Array.ConvertAll(permutation, i => sums[i]));

        static void Check(CholeskyFactorization factor, double[] sums)
        {
            foreach (var value in factor.Solve(sums))
            {
                if (!(Math.Abs(value - 1) <= 1e-8))
                {
                    throw new InvalidOperationException("The factor does not solve the reference system.");
                }
            }
        }
    }

    [Benchmark]
    public CholeskyFactorization Create() => CholeskyFactorization.Create(Matrix);

    [Benchmark]
    public (CholeskyFactorization Factor, int[] Permutation) CreatePivoted()
        => CholeskyFactorization.CreatePivoted(Matrix, 1e-12);
}
