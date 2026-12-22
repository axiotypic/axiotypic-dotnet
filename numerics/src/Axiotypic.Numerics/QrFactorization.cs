// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

/// <summary>
/// A real Householder QR factorization with optional column pivoting. The columns of the input
/// in <see cref="ColumnPermutation"/> order equal Q times R. The factorization owns its storage.
/// </summary>
public sealed class QrFactorization
{
    // Column-major compact form. R occupies the upper triangle. Below each diagonal entry is
    // the tail of a reflector v with implicit leading one, representing H = I - tau v v^T.
    private readonly double[] _packed;
    private readonly double[] _tau;
    private readonly int[] _permutation;

    private QrFactorization(double[] packed, int rows, int columns, bool pivotColumns)
    {
        RowCount = rows;
        ColumnCount = columns;
        _packed = packed;
        _tau = new double[Math.Min(rows, columns)];
        _permutation = DenseMatrix.IdentityPermutation(columns);

        for (var k = 0; k < _tau.Length; k++)
        {
            if (pivotColumns)
            {
                Pivot(k);
            }

            var column = Column(k)[k..];
            _tau[k] = MakeReflector(column);
            for (var j = k + 1; j < columns; j++)
            {
                Reflect(column[1..], _tau[k], Column(j)[k..]);
            }
        }
    }

    /// <summary>Number of rows in the input.</summary>
    public int RowCount { get; }

    /// <summary>Number of columns in the input.</summary>
    public int ColumnCount { get; }

    /// <summary>Original zero-based index of each factored column. Identity if pivoting was disabled.</summary>
    public ReadOnlySpan<int> ColumnPermutation => _permutation;

    /// <summary>
    /// Factors a nonempty, finite matrix in double precision. With pivoting, each step selects
    /// the remaining column with the largest residual norm, keeping the first on ties.
    /// </summary>
    public static QrFactorization Create<T>(in ReadOnlyTensorSpan<T> matrix, bool pivotColumns = false)
        where T : struct, INumberBase<T>
    {
        var (rows, columns) = DenseMatrix.Shape(matrix);
        return new QrFactorization(DenseMatrix.Copy(matrix, rows, columns, columnMajor: true),
            rows, columns, pivotColumns);
    }

    /// <summary>
    /// Returns Q in row-major order. For an m by n input the default shape is m by min(m,n).
    /// Request the full form for m by m.
    /// </summary>
    public double[] GetQ(bool full = false)
    {
        var width = full ? RowCount : _tau.Length;
        var result = new double[checked(RowCount * width)];
        var column = new double[RowCount];
        for (var j = 0; j < width; j++)
        {
            Array.Clear(column);
            column[j] = 1;
            // Reflectors starting below e_j leave it unchanged.
            for (var k = Math.Min(j, _tau.Length - 1); k >= 0; k--)
            {
                Apply(k, column);
            }

            for (var i = 0; i < RowCount; i++)
            {
                result[i * width + j] = column[i];
            }
        }

        return result;
    }

    /// <summary>
    /// Returns upper trapezoidal R in row-major order. The default shape is min(m,n) by n.
    /// Request the full form for m by n, including any trailing zero rows.
    /// </summary>
    public double[] GetR(bool full = false)
    {
        var result = new double[checked((full ? RowCount : _tau.Length) * ColumnCount)];
        for (var j = 0; j < ColumnCount; j++)
        {
            var column = Column(j);
            for (var i = 0; i < Math.Min(j + 1, _tau.Length); i++)
            {
                result[i * ColumnCount + j] = column[i];
            }
        }

        return result;
    }

    /// <summary>
    /// Multiplies a vector of length m by the full Q or its transpose without materialising Q.
    /// The destination may overlap the input.
    /// </summary>
    public void ApplyQ(ReadOnlySpan<double> vector, Span<double> destination, bool transpose = false)
    {
        DenseMatrix.CheckVectors(vector, RowCount, destination, RowCount);
        vector.CopyTo(destination);
        Transform(destination[..RowCount], transpose);
    }

    /// <summary>
    /// Solves a square system or minimises the residual for a tall full-column-rank system.
    /// Returns n coefficients in the original column order for a right-hand side of length m.
    /// </summary>
    public double[] Solve(ReadOnlySpan<double> rightHandSide)
    {
        var result = new double[ColumnCount];
        Solve(rightHandSide, result);
        return result;
    }

    internal void EnsureSolvable()
    {
        if (RowCount < ColumnCount)
        {
            throw new InvalidOperationException("A QR solve requires at least as many rows as columns.");
        }

        double largest = 0;
        var smallest = double.PositiveInfinity;
        for (var i = 0; i < ColumnCount; i++)
        {
            var diagonal = Math.Abs(Column(i)[i]);
            largest = Math.Max(largest, diagonal);
            smallest = Math.Min(smallest, diagonal);
        }

        if (smallest == 0 || smallest / largest <= RowCount * DenseMatrix.MachineEpsilon)
        {
            throw new InvalidOperationException("The matrix is numerically rank deficient.");
        }
    }

    /// <summary>
    /// Writes the solution in original column order. The destination may overlap the right-hand side.
    /// A diagonal of R within max(m,n) times machine precision of the largest diagonal is treated as zero.
    /// </summary>
    /// <exception cref="InvalidOperationException">The system is wide or numerically rank deficient.</exception>
    public void Solve(ReadOnlySpan<double> rightHandSide, Span<double> destination)
    {
        DenseMatrix.CheckVectors(rightHandSide, RowCount, destination, ColumnCount);
        EnsureSolvable();
        var buffer = ArrayPool<double>.Shared.Rent(RowCount);
        try
        {
            var work = buffer.AsSpan(0, RowCount);
            rightHandSide.CopyTo(work);
            Transform(work, transpose: true);
            SolveR(work[..ColumnCount]);
            for (var i = 0; i < ColumnCount; i++)
            {
                destination[_permutation[i]] = work[i];
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(buffer);
        }
    }

    // The leading n by n block of the row-major view stores R transposed in its lower triangle.
    // Callers already checked the rank and supply a vector in pivot order.
    internal void SolveR(Span<double> work, bool transpose = false)
    {
        var factors = new ReadOnlyTensorSpan<double>(_packed, [ColumnCount, RowCount]);
        Triangular.Substitute(factors, work, Triangle.Lower, transpose: !transpose);
    }

    private Span<double> Column(int index) => _packed.AsSpan(index * RowCount, RowCount);

    private void Transform(Span<double> vector, bool transpose)
    {
        // Q = H_0 H_1 ... H_(k-1). Each reflector is symmetric.
        for (var i = 0; i < _tau.Length; i++)
        {
            Apply(transpose ? i : _tau.Length - 1 - i, vector);
        }
    }

    private void Apply(int k, Span<double> vector) => Reflect(Column(k)[(k + 1)..], _tau[k], vector[k..]);

    private void Pivot(int k)
    {
        var best = k;
        double largest = 0;
        for (var j = k; j < ColumnCount; j++)
        {
            // Recompute instead of downdating nearly cancelling squared column norms.
            var norm = DenseMatrix.Norm(Column(j)[k..]);
            if (norm > largest)
            {
                largest = norm;
                best = j;
            }
        }

        if (best == k)
        {
            return;
        }

        (_permutation[k], _permutation[best]) = (_permutation[best], _permutation[k]);
        Jacobi.SwapColumns(_packed, RowCount, k, best);
    }

    private static double MakeReflector(Span<double> x)
    {
        if (x.Length == 1 || TensorPrimitives.MaxMagnitude<double>(x[1..]) == 0)
        {
            return 0;
        }

        // Scale by an exact power of two before forming the norm and x[0] - beta. The latter
        // can overflow even when the final diagonal itself fits. Choose the sign to avoid cancellation.
        var exponent = Math.ILogB(Math.Abs(TensorPrimitives.MaxMagnitude<double>(x)));
        Scale(x, -exponent);
        var beta = -Math.CopySign(Math.Sqrt(TensorPrimitives.Dot<double>(x, x)), x[0]);
        var tau = 1 - x[0] / beta;
        TensorPrimitives.Divide<double>(x[1..], x[0] - beta, x[1..]);
        x[0] = DenseMatrix.CheckResult(Math.ScaleB(beta, exponent));
        return tau;
    }

    private static void Reflect(ReadOnlySpan<double> tail, double tau, Span<double> x)
    {
        if (tau == 0)
        {
            return;
        }

        // Bring tiny vectors into the normal range before computing the projection.
        var maximum = Math.Abs(TensorPrimitives.MaxMagnitude<double>(x));
        var exponent = maximum > 0 && maximum < 1e-280 ? Math.ILogB(maximum) : 0;
        if (exponent != 0)
        {
            Scale(x, -exponent);
        }

        var projection = tau * (x[0] + TensorPrimitives.Dot(tail, x[1..]));
        if (maximum > 1e280)
        {
            // Scaling the entire vector down could erase small, unrelated coordinates.
            // Scale only an overflowing projection, undoing the scale inside the fused update.
            double multiplier = 1;
            if (!double.IsFinite(projection))
            {
                // ||tail|| <= 1 and tau <= 2, so 20 bits suffice even for int.MaxValue entries.
                multiplier = 1 << 20;
                projection = x[0] / multiplier;
                for (var i = 0; i < tail.Length; i++)
                {
                    projection = Math.FusedMultiplyAdd(tail[i], x[i + 1] / multiplier, projection);
                }

                projection *= tau;
            }

            x[0] = DenseMatrix.CheckResult(Math.FusedMultiplyAdd(-multiplier, projection, x[0]));
            for (var i = 0; i < tail.Length; i++)
            {
                x[i + 1] = DenseMatrix.CheckResult(Math.FusedMultiplyAdd(-multiplier * tail[i], projection, x[i + 1]));
            }

            return;
        }

        x[0] -= projection;
        TensorPrimitives.FusedMultiplyAdd(tail, -projection, x[1..], x[1..]);
        if (exponent != 0)
        {
            Scale(x, exponent);
        }
    }

    private static void Scale(Span<double> vector, int exponent)
    {
        for (var i = 0; i < vector.Length; i++)
        {
            vector[i] = DenseMatrix.CheckResult(Math.ScaleB(vector[i], exponent));
        }
    }
}
