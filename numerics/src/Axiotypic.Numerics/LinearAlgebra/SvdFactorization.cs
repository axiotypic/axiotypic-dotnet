// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics.LinearAlgebra;

/// <summary>Real singular value decomposition A = U diag(σ) Vᵀ with reusable minimum-norm solves.</summary>
/// <remarks>
/// <para>Factors are owned by this instance. Rank and solves use the original column units.</para>
/// <para>
/// The one-sided Jacobi method finds the factors. See
/// <see href="https://doi.org/10.1137/0613074">Demmel and Veselić (1992)</see>, and
/// <see href="https://doi.org/10.1137/140952429">Novaković (2015)</see> for the rotations in blocks.
/// <see href="https://doi.org/10.1007/BF02163027">Golub and Reinsch (1970)</see> describe the pseudoinverse and the
/// minimum-norm solution.
/// </para>
/// </remarks>
public sealed class SvdFactorization
{
    private readonly double[] _u;
    private readonly double[] _v;
    private readonly double[] _values;
    private readonly Scaled[] _norms;

    private SvdFactorization(int rows, int columns, double[] work)
    {
        RowCount = rows;
        ColumnCount = columns;
        var count = Math.Min(rows, columns);
        var height = Math.Max(rows, columns);
        var right = Jacobi.Identity(count);
        _norms = JacobiSvd.Decompose(work, height, count, right);
        _values = Values(_norms);
        var j = 0;
        for (; j < count && _values[j] != 0; j++)
        {
            var column = work.AsSpan(j * height, height);
            PinnedPrimitives.Divide<double>(column, _norms[j].Value, column);
        }

        JacobiSvd.CompleteBasis(work, height, j, count);
        // For a wide input we decomposed the transpose. Both bases are column-major.
        (_u, _v) = rows >= columns ? (work, right) : (right, work);
    }

    /// <summary>Number of rows in the input.</summary>
    public int RowCount { get; }

    /// <summary>Number of columns in the input.</summary>
    public int ColumnCount { get; }

    /// <summary>Singular values in descending order, including zeros.</summary>
    public ReadOnlySpan<double> SingularValues => _values;

    /// <summary>Numerical rank at the default relative tolerance.</summary>
    public int Rank => GetRank();

    /// <summary>Copies and decomposes a nonempty, real, finite rectangular matrix in double precision.</summary>
    /// <exception cref="NumericsArgumentException">The input is not a nonempty matrix of finite real numbers.</exception>
    /// <exception cref="InvalidOperationException">The Jacobi iteration did not converge.</exception>
    /// <exception cref="OverflowException">A result exceeds the range of double precision.</exception>
    public static SvdFactorization Create<T>(in ReadOnlyTensorSpan<T> matrix) where T : struct, INumberBase<T>
        => Create(matrix, nameof(matrix));

    internal static SvdFactorization Create<T>(in ReadOnlyTensorSpan<T> matrix, string name)
        where T : struct, INumberBase<T>
    {
        var (m, n) = DenseMatrix.Shape(matrix, name: name);
        return new(m, n, DenseMatrix.Copy(matrix, m, n, columnMajor: m >= n, name));
    }

    /// <summary>Computes descending singular values without accumulating singular vectors.</summary>
    /// <exception cref="NumericsArgumentException">The input is not a nonempty matrix of finite real numbers.</exception>
    /// <exception cref="InvalidOperationException">The Jacobi iteration did not converge.</exception>
    /// <exception cref="OverflowException">A result exceeds the range of double precision.</exception>
    public static double[] ComputeSingularValues<T>(in ReadOnlyTensorSpan<T> matrix) where T : struct, INumberBase<T>
    {
        var (m, n) = DenseMatrix.Shape(matrix);
        var work = DenseMatrix.Copy(matrix, m, n, columnMajor: m >= n);
        return Values(JacobiSvd.Decompose(work, Math.Max(m, n), Math.Min(m, n), null));
    }

    private static double[] Values(Scaled[] norms)
    {
        var values = new double[norms.Length];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = DenseMatrix.CheckResult(norms[i].Restore());
        }

        return values;
    }

    /// <summary>Returns U as a new matrix, m by min(m,n) or m by m for the full basis.</summary>
    public NumericMatrix<double> GetU(bool full = false) =>
        new(CopyU(full), RowCount, full ? RowCount : _values.Length);

    // For code in the libraries that reads the entries row by row from one array.
    internal double[] CopyU(bool full = false)
    {
        var basis = full ? Extend(_u, RowCount) : _u;
        return Jacobi.ToRowMajor(basis, RowCount, basis.Length / RowCount);
    }

    /// <summary>Returns Vᵀ as a new matrix, min(m,n) by n or n by n for the full basis.</summary>
    public NumericMatrix<double> GetVT(bool full = false) =>
        new(CopyVT(full), full ? ColumnCount : _values.Length, ColumnCount);

    internal double[] CopyVT(bool full = false)
        => full && ColumnCount > _values.Length ? Extend(_v, ColumnCount) : (double[])_v.Clone();

    private double[] Extend(double[] basis, int rows)
    {
        if (_values.Length == rows)
        {
            return basis;
        }

        var full = new double[checked(rows * rows)];
        basis.CopyTo(full, 0);
        JacobiSvd.CompleteBasis(full, rows, _values.Length, rows);
        return full;
    }

    /// <summary>
    /// Counts singular values strictly above σ₁ times the specified finite, nonnegative tolerance.
    /// The default is max(m,n) times 2⁻⁵². Zero keeps every positive singular value.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="relativeTolerance"/> is negative or not finite.</exception>
    public int GetRank(double? relativeTolerance = null)
    {
        ValidateTolerance(relativeTolerance);
        var tolerance = relativeTolerance ?? Math.Max(RowCount, ColumnCount) * DoubleConstants.MachineEpsilon;
        var cutoff = RankCutoff(_values[0], tolerance);
        var rank = 0;
        while (rank < _values.Length && _values[rank] > cutoff)
        {
            rank++;
        }

        return rank;
    }

    internal static void ValidateTolerance(double? relativeTolerance)
    {
        if (relativeTolerance is double value && (!double.IsFinite(value) || value < 0))
        {
            throw new ArgumentOutOfRangeException(nameof(relativeTolerance));
        }
    }

    // A strict comparison with the exact product is equivalent to comparing
    // with that product rounded down. Test the rounding direction with the
    // mantissas so even a subnormal product has a representable error.
    private static double RankCutoff(double largest, double tolerance)
    {
        var product = largest * tolerance;
        if (product == 0 || double.IsInfinity(product))
        {
            return product;
        }

        var a = new Scaled(largest, 0).Normalize();
        var b = new Scaled(tolerance, 0).Normalize();
        var rounded = Math.ScaleB(product, -a.Exponent - b.Exponent);
        return Math.FusedMultiplyAdd(a.Value, b.Value, -rounded) < 0 ? double.BitDecrement(product) : product;
    }

    /// <summary>Returns the minimum-norm least-squares solution using the cutoff in <see cref="GetRank"/>.</summary>
    /// <exception cref="NumericsArgumentException">The right-hand side has the wrong length or a nonfinite entry.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="relativeTolerance"/> is negative or not finite.</exception>
    /// <exception cref="OverflowException">An entry of the solution exceeds the range of double precision.</exception>
#pragma warning disable RS0026 // Only the other overload takes a destination.
    public double[] Solve(ReadOnlySpan<double> rightHandSide, double? relativeTolerance = null)
#pragma warning restore RS0026
    {
        var result = new double[ColumnCount];
        Solve(rightHandSide, result, relativeTolerance);
        return result;
    }

    /// <summary>Writes the minimum-norm solution. Input and destination may overlap.</summary>
    /// <exception cref="NumericsArgumentException">The right-hand side has the wrong length or a nonfinite entry,
    /// or the destination is too short.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="relativeTolerance"/> is negative or not finite.</exception>
    /// <exception cref="OverflowException">An entry of the solution exceeds the range of double precision.</exception>
#pragma warning disable RS0026 // Only this overload takes a destination.
    public void Solve(ReadOnlySpan<double> rightHandSide, Span<double> destination, double? relativeTolerance = null)
#pragma warning restore RS0026
    {
        DenseMatrix.CheckVectors(rightHandSide, RowCount, destination, ColumnCount);
        SolveWithRank(rightHandSide, destination, GetRank(relativeTolerance));
    }

    internal void SolveWithRank(ReadOnlySpan<double> rightHandSide, Span<double> destination, int rank)
    {
        if (rank == 0)
        {
            destination[..ColumnCount].Clear();
            return;
        }

        Scaled[]? rented = null;
        Span<Scaled> weights = rank <= 128 ? stackalloc Scaled[rank]
            : (rented = ArrayPool<Scaled>.Shared.Rent(rank)).AsSpan(0, rank);
        try
        {
            for (var j = 0; j < rank; j++)
            {
                var u = _u.AsSpan(j * RowCount, RowCount);
                weights[j] = Divide(SpectralProduct.Dot(u, rightHandSide), _norms[j]);
            }

            for (var i = 0; i < ColumnCount; i++)
            {
                destination[i] = SpectralProduct.Combine(_v, i, ColumnCount, weights);
            }
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<Scaled>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Returns the Moore-Penrose pseudoinverse of the retained matrix as a new n by m matrix.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="relativeTolerance"/> is negative or not finite.</exception>
    /// <exception cref="OverflowException">A result exceeds the range of double precision.</exception>
    public NumericMatrix<double> GetPseudoInverse(double? relativeTolerance = null)
    {
        var rank = GetRank(relativeTolerance);
        var result = new double[checked(ColumnCount * RowCount)];
        if (rank == 0)
        {
            return new(result, ColumnCount, RowCount);
        }

        if (CompensatedLanes.IsHardwareAccelerated)
        {
            CombineRows(rank, result);
            return new(result, ColumnCount, RowCount);
        }

        var weights = new Scaled[rank];
        for (var j = 0; j < RowCount; j++)
        {
            for (var k = 0; k < rank; k++)
            {
                weights[k] = Divide(new Scaled(_u[k * RowCount + j], 0), _norms[k]);
            }

            for (var i = 0; i < ColumnCount; i++)
            {
                result[i * RowCount + j] = SpectralProduct.Combine(_v, i, ColumnCount, weights);
            }
        }

        return new(result, ColumnCount, RowCount);
    }

    // Column j of the pseudoinverse combines the rows of Vᵀ with the weights U[j, k] / σₖ. Store them
    // by k, so that the vector kernel evaluates several columns of each row of the result at once.
    private void CombineRows(int rank, double[] result)
    {
        var count = checked(rank * RowCount);
        // Rent the scaled columns of U, the smallest magnitude in each and one column of Vᵀ, so that
        // the result is the only allocation. The flags must start clear, since Divide only sets them.
        var values = ArrayPool<double>.Shared.Rent(checked(count + 2 * rank));
        var flags = ArrayPool<bool>.Shared.Rent(checked(2 * RowCount));
        try
        {
            var weights = values.AsSpan(0, count);
            var smallest = values.AsSpan(count, rank);
            var entries = values.AsSpan(count + rank, rank);
            var scaledColumns = flags.AsSpan(0, RowCount);
            var recompute = flags.AsSpan(RowCount, RowCount);
            scaledColumns.Clear();
            recompute.Clear();
            for (var k = 0; k < rank; k++)
            {
                var row = weights.Slice(k * RowCount, RowCount);
                Divide(_u.AsSpan(k * RowCount, RowCount), _norms[k], row, scaledColumns);
                smallest[k] = DenseMatrix.SmallestNonzero(row);
            }

            // Even one incomplete vector needs the scalar calculation. Reuse one column of weights
            // and repeat the division only for columns that need separate exponents.
            using var buffer = new PooledBuffer<Scaled>(rank);
            var column = buffer.Values;
            for (var i = 0; i < ColumnCount; i++)
            {
                for (var k = 0; k < rank; k++)
                {
                    entries[k] = _v[k * ColumnCount + i];
                }

                // The kernel repeats SpectralProduct.Combine for each element. It leaves the
                // exceptional elements, and any that do not fill a vector, to that method.
                var row = result.AsSpan(i * RowCount, RowCount);
                CompensatedLanes.Combine(weights, RowCount, entries, smallest, row, recompute);
                for (var j = 0; j < RowCount; j++)
                {
                    if (!recompute[j] && !scaledColumns[j])
                    {
                        continue;
                    }

                    for (var k = 0; k < rank; k++)
                    {
                        var index = k * RowCount + j;
                        column[k] = scaledColumns[j]
                            ? Divide(new Scaled(_u[index], 0), _norms[k])
                            : new Scaled(weights[index], 0);
                    }

                    row[j] = SpectralProduct.Combine(_v, i, ColumnCount, column);
                }
            }
        }
        finally
        {
            ArrayPool<bool>.Shared.Return(flags);
            ArrayPool<double>.Shared.Return(values);
        }
    }

    // Writes the value of Divide(new Scaled(x, 0), norm) for each x and flags each one that keeps an exponent.
    // Divide divides the normalized operands and rescales the quotient by a power of two. When σ is a normal
    // double and the direct quotient is normal with a margin, both quotients round at the same precision.
    internal static void Divide(ReadOnlySpan<double> projections, Scaled norm, Span<double> quotients,
        Span<bool> scaled)
    {
        var normalized = norm.Normalize();
        var divisor = Math.ScaleB(normalized.Value, normalized.Exponent);
        var direct = double.IsNormal(divisor);
        if (direct)
        {
            PinnedPrimitives.Divide(projections, divisor, quotients);
        }

        for (var j = 0; j < projections.Length; j++)
        {
            if (direct && Math.Abs(quotients[j]) is >= 2 * DoubleConstants.SmallestNormal and <= double.MaxValue)
            {
                continue;
            }

            var quotient = Divide(new Scaled(projections[j], 0), norm);
            quotients[j] = quotient.Value;
            scaled[j] |= quotient.Exponent != 0;
        }
    }

    // Ordinarily each projection fits directly in a double. Keep the exponent
    // separate when an intermediate would otherwise overflow or lose precision.
    internal static Scaled Divide(Scaled projection, Scaled norm)
    {
        var quotient = projection.Ratio(norm);
        if (double.IsNormal(quotient) || projection.Value == 0)
        {
            return new(quotient, 0);
        }

        var p = projection.Normalize();
        var n = norm.Normalize();
        return new(p.Value / n.Value, p.Exponent - n.Exponent);
    }
}
