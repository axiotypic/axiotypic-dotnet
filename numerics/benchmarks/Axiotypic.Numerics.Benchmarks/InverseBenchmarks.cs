// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

/// <summary>Compares the inverse from a factorization with a solve for each column of the identity.</summary>
[MemoryDiagnoser]
public class InverseBenchmarks
{
    private CholeskyFactorization _cholesky = null!;
    private LuFactorization _lu = null!;

    [Params(4, 16, 64, 256, 1024)]
    public int Order { get; set; }

    /// <summary>Whether only the blocks of ten rows and columns along the diagonal have nonzero entries.</summary>
    [Params(false, true)]
    public bool IsBlockDiagonal { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        // Symmetric, with a diagonal that exceeds the sum of the other entries of its row.
        var rng = new Pcg64Dxsm(9214);
        var data = new double[Order * Order];
        for (var i = 0; i < Order; i++)
        {
            data[i * Order + i] = Order;
            for (var j = 0; j < i; j++)
            {
                var value = 2 * rng.NextDouble() - 1;
                data[i * Order + j] = data[j * Order + i] = !IsBlockDiagonal || i / 10 == j / 10 ? value : 0;
            }
        }

        var matrix = new ReadOnlyTensorSpan<double>(data, [Order, Order]);
        _cholesky = CholeskyFactorization.Create(matrix);
        _lu = LuFactorization.Create(matrix);
        foreach (var inverse in new[] { CholeskyInverse(), CholeskySolve(), LuInverse(), LuSolve() })
        {
            var product = new NumericMatrix<double>(Order, Order);
            Matrix.Multiply(matrix, inverse.AsReadOnlyTensorSpan(), product.AsTensorSpan());
            for (var i = 0; i < Order; i++)
            {
                for (var j = 0; j < Order; j++)
                {
                    if (!(Math.Abs(product[i, j] - (i == j ? 1 : 0)) <= 1e-12))
                    {
                        throw new InvalidOperationException("The inverse failed its setup check.");
                    }
                }
            }
        }
    }

    private NumericMatrix<double> CreateIdentity()
    {
        var identity = new NumericMatrix<double>(Order, Order);
        for (var i = 0; i < Order; i++)
        {
            identity[i, i] = 1;
        }

        return identity;
    }

    [Benchmark] public NumericMatrix<double> CholeskyInverse() => _cholesky.GetInverse();
    [Benchmark] public NumericMatrix<double> LuInverse() => _lu.GetInverse();

    [Benchmark]
    public NumericMatrix<double> CholeskySolve()
    {
        var identity = CreateIdentity();
        _cholesky.SolveMany(identity.AsReadOnlyTensorSpan(), identity.AsTensorSpan());
        return identity;
    }

    [Benchmark]
    public NumericMatrix<double> LuSolve()
    {
        var identity = CreateIdentity();
        _lu.SolveMany(identity.AsReadOnlyTensorSpan(), identity.AsTensorSpan());
        return identity;
    }
}
