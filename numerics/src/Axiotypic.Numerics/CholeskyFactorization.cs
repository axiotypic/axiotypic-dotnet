// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

/// <summary>
/// Real Cholesky factorization A = L Lᵀ of a symmetric positive definite matrix.
/// The factorization owns its storage.
/// </summary>
public sealed class CholeskyFactorization
{
    // L with its mirror image above the diagonal, so that both triangular solves read along rows.
    private readonly double[] _factor;

    private CholeskyFactorization(double[] matrix, int order)
    {
        Order = order;
        _factor = matrix;
        for (var i = 0; i < order; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                var index = i * order + j;
                var sum = matrix[index];
                if (sum != matrix[j * order + i])
                {
                    throw new NumericsArgumentException("The matrix must be symmetric.", nameof(matrix));
                }

                // A vectorised product has a fixed cost that short rows do not repay.
                if (j < 32)
                {
                    for (var k = 0; k < j; k++)
                    {
                        sum = Math.FusedMultiplyAdd(-matrix[i * order + k], matrix[j * order + k], sum);
                    }
                }
                else
                {
                    sum -= TensorPrimitives.Dot<double>(matrix.AsSpan(i * order, j), matrix.AsSpan(j * order, j));
                }

                if (i == j)
                {
                    if (sum <= 0)
                    {
                        throw new NumericsArgumentException("The matrix must be positive definite.", nameof(matrix));
                    }

                    matrix[index] = DenseMatrix.CheckResult(Math.Sqrt(sum));
                }
                else
                {
                    matrix[index] = matrix[j * order + i] = DenseMatrix.CheckResult(sum / matrix[j * order + j]);
                }
            }
        }
    }

    /// <summary>Number of rows and columns in the input.</summary>
    public int Order { get; }

    /// <summary>
    /// Factors a nonempty square matrix in double precision. Both triangles are read and must agree
    /// exactly after conversion. All entries must be finite and the matrix must be positive definite.
    /// </summary>
    public static CholeskyFactorization Create<T>(in ReadOnlyTensorSpan<T> matrix) where T : struct, INumberBase<T>
    {
        var (order, _) = DenseMatrix.Shape(matrix, square: true);
        return new CholeskyFactorization(DenseMatrix.Copy(matrix, order, order), order);
    }

    /// <summary>Returns a row-major copy of the lower triangular factor.</summary>
    public double[] GetL()
    {
        var result = (double[])_factor.Clone();
        for (var i = 0; i < Order; i++)
        {
            result.AsSpan(i * Order + i + 1, Order - i - 1).Clear();
        }

        return result;
    }

    /// <summary>Solves a system with one right-hand side.</summary>
    public double[] Solve(ReadOnlySpan<double> rightHandSide)
    {
        var result = new double[Order];
        Solve(rightHandSide, result);
        return result;
    }

    /// <summary>Writes the solution. The destination may overlap the right-hand side.</summary>
    public void Solve(ReadOnlySpan<double> rightHandSide, Span<double> destination)
    {
        DenseMatrix.CheckVectors(rightHandSide, Order, destination, Order);
        var solution = destination[..Order];
        rightHandSide.CopyTo(solution);
        var factor = new ReadOnlyTensorSpan<double>(_factor, [Order, Order]);
        Triangular.Substitute(factor, solution, Triangle.Lower);
        Triangular.Substitute(factor, solution, Triangle.Upper);
    }
}
