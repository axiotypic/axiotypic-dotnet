// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics.LinearAlgebra;

/// <summary>Real eigendecomposition of a finite symmetric matrix, A = Q diag(λ) Qᵀ.</summary>
/// <remarks>
/// For order 16 or more the solver first tries reduction to tridiagonal form followed by QL sweeps. See
/// <see href="https://doi.org/10.1007/BF02161841">Martin, Reinsch and Wilkinson (1968)</see> and
/// <see href="https://doi.org/10.1007/BF02166681">Bowdler, Martin, Reinsch and Wilkinson (1968)</see>. It uses Jacobi
/// rotations for smaller matrices, when reduction could lose too much accuracy or when QL fails to converge. See
/// <see href="https://doi.org/10.1007/BF02165223">Rutishauser (1966)</see> and
/// <see href="https://doi.org/10.1137/0613074">Demmel and Veselić (1992)</see>.
/// </remarks>
public sealed class SymmetricEigenDecomposition
{
    private readonly double[] _values;
    private readonly double[] _vectors;

    private SymmetricEigenDecomposition(double[] values, double[] vectors)
    {
        _values = values;
        _vectors = vectors;
    }

    /// <summary>Number of rows and columns.</summary>
    public int Order => _values.Length;

    /// <summary>Eigenvalues in ascending order, including multiplicities.</summary>
    public ReadOnlySpan<double> Eigenvalues => _values;

    /// <summary>Copies and decomposes a nonempty matrix with exactly matching triangles.</summary>
    /// <remarks>
    /// If rounding can make the triangles differ, choose one with
    /// <see cref="Create{T}(in ReadOnlyTensorSpan{T}, Triangle)"/>.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The input is not a nonempty symmetric matrix of finite real numbers
    /// after conversion to double precision.</exception>
    /// <exception cref="InvalidOperationException">The Jacobi iteration did not converge.</exception>
    /// <exception cref="OverflowException">A result exceeds the range of double precision.</exception>
    public static SymmetricEigenDecomposition Create<T>(in ReadOnlyTensorSpan<T> matrix)
        where T : struct, INumberBase<T>
    {
        var (n, _) = DenseMatrix.Shape(matrix, square: true);
        return DecomposeInPlace(DenseMatrix.Copy(matrix, n, n), n);
    }

    /// <summary>Decomposes the symmetric matrix that one triangle of a nonempty square matrix gives.</summary>
    /// <remarks>
    /// The other triangle is not read, so its entries can differ or be NaN. Use this for a product such as F P Fᵀ, whose
    /// triangles can differ by rounding. To check that both triangles agree, call
    /// <see cref="Create{T}(in ReadOnlyTensorSpan{T})"/> instead.
    /// </remarks>
    /// <param name="matrix">The matrix that holds the triangle.</param>
    /// <param name="triangle">The triangle to read. It includes the diagonal.</param>
    /// <exception cref="NumericsArgumentException">
    /// The matrix is empty or not square, or an entry of the triangle is not real and finite.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="triangle"/> is not a named value.</exception>
    /// <exception cref="InvalidOperationException">The Jacobi iteration did not converge.</exception>
    /// <exception cref="OverflowException">A result exceeds the range of double precision.</exception>
    public static SymmetricEigenDecomposition Create<T>(in ReadOnlyTensorSpan<T> matrix, Triangle triangle)
        where T : struct, INumberBase<T>
    {
        var (n, _) = DenseMatrix.Shape(matrix, square: true);
        return DecomposeInPlace(DenseMatrix.CopyTriangle(matrix, n, triangle), n);
    }

    // Uses the matrix as scratch.
    private static SymmetricEigenDecomposition DecomposeInPlace(double[] matrix, int n)
    {
        var vectors = new double[matrix.Length];
        return new(Decompose(matrix, n, vectors), vectors);
    }

    /// <summary>Computes ascending eigenvalues without accumulating eigenvectors.</summary>
    /// <exception cref="NumericsArgumentException">The input is not a nonempty symmetric matrix of finite real numbers
    /// after conversion to double precision.</exception>
    /// <exception cref="InvalidOperationException">The Jacobi iteration did not converge.</exception>
    /// <exception cref="OverflowException">A result exceeds the range of double precision.</exception>
    public static double[] ComputeEigenvalues<T>(in ReadOnlyTensorSpan<T> matrix)
        where T : struct, INumberBase<T>
    {
        var (n, _) = DenseMatrix.Shape(matrix, square: true);
        return Decompose(DenseMatrix.Copy(matrix, n, n), n, null);
    }

    /// <summary>
    /// Computes the ascending eigenvalues of the symmetric matrix that one triangle of a square matrix gives.
    /// </summary>
    /// <remarks>The other triangle is not read, so its entries can differ or be NaN.</remarks>
    /// <param name="matrix">The nonempty matrix that holds the triangle.</param>
    /// <param name="triangle">The triangle to read. It includes the diagonal.</param>
    /// <exception cref="NumericsArgumentException">
    /// The matrix is empty or not square, or an entry of the triangle is not real and finite.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="triangle"/> is not a named value.</exception>
    /// <exception cref="InvalidOperationException">The Jacobi iteration did not converge.</exception>
    /// <exception cref="OverflowException">A result exceeds the range of double precision.</exception>
    public static double[] ComputeEigenvalues<T>(in ReadOnlyTensorSpan<T> matrix, Triangle triangle)
        where T : struct, INumberBase<T>
    {
        var (n, _) = DenseMatrix.Shape(matrix, square: true);
        return Decompose(DenseMatrix.CopyTriangle(matrix, n, triangle), n, null);
    }

    /// <summary>Returns Q as a new matrix. Each column is a unit eigenvector in eigenvalue order.</summary>
    public NumericMatrix<double> GetEigenvectors() => new(Jacobi.ToRowMajor(_vectors, Order, Order), Order, Order);

    private const double Tiny = 1e-150;

    // Uses the matrix as scratch, and overwrites the vectors. Eigenvector p starts at p * n.
    private static double[] Decompose(double[] matrix, int n, double[]? vectors)
    {
        for (var p = 0; p < n; p++)
        {
            for (var q = 0; q < p; q++)
            {
                if (matrix[p * n + q] != matrix[q * n + p])
                {
                    throw new NumericsArgumentException("Expected a symmetric matrix.", nameof(matrix));
                }
            }
        }

        var values = new double[n];
        if (n < TridiagonalEigen.MinOrder || !TridiagonalEigen.TryDecompose(matrix, n, values, vectors))
        {
            DecomposeByRotations(matrix, n, values, vectors);
        }

        return values;
    }

    // The Jacobi method, for a small matrix and for variables whose scales differ too much for the other method. See
    // Rutishauser (1966), The Jacobi Method for Real Symmetric Matrices, https://doi.org/10.1007/BF02165223. The test
    // of a negligible entry is that of Demmel and Veselić (1992), Algorithm 3.1, https://doi.org/10.1137/0613074.
    internal static void DecomposeByRotations(double[] matrix, int n, double[] values, double[]? vectors)
    {
        if (vectors is not null)
        {
            Jacobi.Identity(vectors, n);
        }

        var shifts = HasTinyCoupling(matrix, n) ? ScaleTinyBlocks(matrix, n) : null;
        Diagonalize(matrix, n, vectors);
        for (var i = 0; i < n; i++)
        {
            values[i] = DenseMatrix.CheckResult(Math.ScaleB(matrix[i * n + i], -(shifts?[i] ?? 0)));
        }

        for (var i = 0; i < n; i++)
        {
            var index = i;
            for (var j = i + 1; j < n; j++)
            {
                if (values[j] < values[index])
                {
                    index = j;
                }
            }

            if (index != i)
            {
                (values[index], values[i]) = (values[i], values[index]);
                if (vectors is not null)
                {
                    Jacobi.SwapColumns(vectors, n, i, index);
                }
            }
        }
    }

    private static bool HasTinyCoupling(double[] matrix, int n)
    {
        for (var p = 0; p < n; p++)
        {
            for (var q = 0; q < p; q++)
            {
                if (Math.Abs(matrix[p * n + q]) is > 0 and < Tiny)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Nonzero off-diagonal entries connect indices into independent blocks.
    // A rotation never mixes blocks, so each can use its own power of two
    // without changing eigenvectors, even if the indices are interleaved.
    private static int[] ScaleTinyBlocks(double[] a, int n)
    {
        var shifts = new int[n];
        Array.Fill(shifts, -1);
        var block = new int[n];
        for (var start = 0; start < n; start++)
        {
            if (shifts[start] >= 0)
            {
                continue;
            }

            shifts[start] = 0;
            block[0] = start;
            var count = 1;
            var maximum = 0.0;
            for (var k = 0; k < count; k++)
            {
                var row = a.AsSpan(block[k] * n, n);
                for (var j = 0; j < n; j++)
                {
                    if (row[j] == 0)
                    {
                        continue;
                    }

                    maximum = Math.Max(maximum, Math.Abs(row[j]));
                    if (shifts[j] < 0)
                    {
                        shifts[j] = 0;
                        block[count++] = j;
                    }
                }
            }

            if (count == 1 || maximum >= Tiny)
            {
                continue;
            }

            var shift = -Math.ILogB(maximum);
            for (var k = 0; k < count; k++)
            {
                shifts[block[k]] = shift;
                var row = a.AsSpan(block[k] * n, n);
                for (var j = 0; j < count; j++)
                {
                    row[block[j]] = Math.ScaleB(row[block[j]], shift);
                }
            }
        }

        return shifts;
    }

    // Reads and updates only the diagonal and the upper triangle.
    private static void Diagonalize(double[] a, int n, double[]? vectors)
    {
        for (var sweep = 0; sweep < Jacobi.MaxSweeps; sweep++)
        {
            var changed = false;
            for (var p = 0; p < n - 1; p++)
            {
                for (var q = p + 1; q < n; q++)
                {
                    var off = a[p * n + q];
                    var x = a[p * n + p];
                    var y = a[q * n + q];
                    if (off == 0 || Math.Abs(off)
                        <= DoubleConstants.MachineEpsilon * Math.Sqrt(Math.Abs(x)) * Math.Sqrt(Math.Abs(y)))
                    {
                        continue;
                    }

                    // Use the root of t² + (y - x) / off * t - 1 = 0 with |t| ≤ 1.
                    // Scaling before subtraction also handles opposite large diagonals.
                    var scale = Math.Max(Math.Abs(off), Math.Max(Math.Abs(x), Math.Abs(y)));
                    var delta = y / scale - x / scale;
                    var twice = 2 * (off / scale);
                    var t = delta == 0 ? Math.CopySign(1, off)
                        : twice / (delta + Math.CopySign(double.Hypot(delta, twice), delta));
                    var c = Jacobi.Cosine(t);
                    var s = t * c;
                    a[p * n + p] = DenseMatrix.CheckResult(Math.FusedMultiplyAdd(-t, off, x));
                    a[q * n + q] = DenseMatrix.CheckResult(Math.FusedMultiplyAdd(t, off, y));
                    a[p * n + q] = 0;
                    for (var i = 0; i < p; i++)
                    {
                        Rotate(ref a[i * n + p], ref a[i * n + q], c, s);
                    }

                    for (var i = p + 1; i < q; i++)
                    {
                        Rotate(ref a[p * n + i], ref a[i * n + q], c, s);
                    }

                    for (var i = q + 1; i < n; i++)
                    {
                        Rotate(ref a[p * n + i], ref a[q * n + i], c, s);
                    }

                    if (vectors is not null)
                    {
                        Jacobi.Rotate(vectors.AsSpan(p * n, n), vectors.AsSpan(q * n, n), c, t);
                    }

                    changed = true;
                }
            }

            if (!changed)
            {
                return;
            }
        }

        throw new InvalidOperationException("The symmetric eigensolver did not converge.");

        static void Rotate(ref double x, ref double y, double cosine, double sine) =>
            (x, y) = (cosine * x - sine * y, sine * x + cosine * y);
    }
}
