// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Numerics.Tensors;
using static Axiotypic.Numerics.LeastSquares;

namespace Axiotypic.Numerics;

/// <summary>Real singular value decomposition A = U diag(σ) Vᵀ with reusable minimum-norm solves.</summary>
/// <remarks>Factors are owned by this instance. Rank and solves use the original column units.</remarks>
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
            TensorPrimitives.Divide<double>(column, _norms[j].Value, column);
        }

        JacobiSvd.CompleteBasis(work, height, j, count);
        // For a wide input we decomposed the transpose. Both bases are column-major.
        (_u, _v) = rows >= columns ? (work, right) : (right, work);
    }

    /// <summary>Number of observations.</summary>
    public int RowCount { get; }

    /// <summary>Number of variables.</summary>
    public int ColumnCount { get; }

    /// <summary>Singular values in descending order, including zeros.</summary>
    public ReadOnlySpan<double> SingularValues => _values;

    /// <summary>Numerical rank at the default relative tolerance.</summary>
    public int Rank => GetRank();

    /// <summary>Copies and decomposes a nonempty finite rectangular matrix in double precision.</summary>
    /// <exception cref="InvalidOperationException">The Jacobi iteration did not converge.</exception>
    public static SvdFactorization Create<T>(in ReadOnlyTensorSpan<T> matrix) where T : struct, INumberBase<T>
        => Create(matrix, nameof(matrix));

    internal static SvdFactorization Create<T>(in ReadOnlyTensorSpan<T> matrix, string name)
        where T : struct, INumberBase<T>
    {
        var (m, n) = DenseMatrix.Shape(matrix, name: name);
        return new(m, n, DenseMatrix.Copy(matrix, m, n, columnMajor: m >= n, name));
    }

    /// <summary>Computes descending singular values without accumulating singular vectors.</summary>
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

    /// <summary>Returns U in row-major order, m by min(m,n) or m by m for the full basis.</summary>
    public double[] GetU(bool full = false)
    {
        var basis = full ? Extend(_u, RowCount) : _u;
        return Jacobi.ToRowMajor(basis, RowCount, basis.Length / RowCount);
    }

    /// <summary>Returns Vᵀ in row-major order, min(m,n) by n or n by n for the full basis.</summary>
    public double[] GetVT(bool full = false)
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
    public int GetRank(double? relativeTolerance = null)
    {
        ValidateTolerance(relativeTolerance);
        var tolerance = relativeTolerance ?? Math.Max(RowCount, ColumnCount) * DenseMatrix.MachineEpsilon;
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
    public double[] Solve(ReadOnlySpan<double> rightHandSide, double? relativeTolerance = null)
    {
        var result = new double[ColumnCount];
        Solve(rightHandSide, result, relativeTolerance);
        return result;
    }

    /// <summary>Writes the minimum-norm solution. Input and destination may overlap.</summary>
    public void Solve(ReadOnlySpan<double> rightHandSide, Span<double> destination, double? relativeTolerance = null)
    {
        DenseMatrix.CheckVectors(rightHandSide, RowCount, destination, ColumnCount);
        SolveWithRank(rightHandSide, destination, GetRank(relativeTolerance));
    }

    internal void SolveWithRank(ReadOnlySpan<double> rightHandSide, Span<double> destination, int rank)
    {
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

    /// <summary>Returns the n by m Moore-Penrose pseudoinverse of the retained matrix in row-major order.</summary>
    public double[] GetPseudoInverse(double? relativeTolerance = null)
    {
        var rank = GetRank(relativeTolerance);
        var result = new double[checked(ColumnCount * RowCount)];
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

        return result;
    }

    // Ordinarily each projection fits directly in a double. Keep the exponent
    // separate when an intermediate would otherwise overflow or lose precision.
    private static Scaled Divide(Scaled projection, Scaled norm)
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
