// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics.LinearAlgebra;

/// <summary>
/// A real Householder QR factorization with optional column pivoting. The columns of the input
/// in <see cref="ColumnPermutation"/> order equal Q times R. The factorization owns its storage.
/// </summary>
/// <remarks>See <see href="https://doi.org/10.1007/BF01436084">Businger and Golub (1965)</see>.</remarks>
public sealed class QrFactorization
{
    // Column-major compact form. R occupies the upper triangle. Below each diagonal entry is
    // the tail of a reflector v with implicit leading one, representing H = I - tau v v^T.
    private readonly double[] _packed;
    private readonly double[] _tau;
    private readonly int[] _permutation;
    private readonly double _smallestReflectorEntry = 1;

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
            // Each solve can check for underflow in a tail update without scanning the tail again.
            // The last reflector's tail does not contribute to the coefficients.
            if (_tau[k] != 0 && k + 1 < _tau.Length)
            {
                var smallest = DenseMatrix.SmallestNonzero(column[1..]);
                if (smallest != 0)
                {
                    _smallestReflectorEntry = Math.Min(_smallestReflectorEntry, smallest);
                }
            }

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
    /// Factors a nonempty, real, finite matrix in double precision. With pivoting, each step selects
    /// the remaining column with the largest residual norm, keeping the first on ties.
    /// </summary>
    /// <exception cref="NumericsArgumentException">The input is not a nonempty matrix of finite real numbers.</exception>
    /// <exception cref="OverflowException">A result exceeds the range of double precision.</exception>
    public static QrFactorization Create<T>(in ReadOnlyTensorSpan<T> matrix, bool pivotColumns = false)
        where T : struct, INumberBase<T>
    {
        var (rows, columns) = DenseMatrix.Shape(matrix);
        return new QrFactorization(DenseMatrix.Copy(matrix, rows, columns, columnMajor: true),
            rows, columns, pivotColumns);
    }

    /// <summary>
    /// Returns Q as a new matrix. For an m by n input the default shape is m by min(m,n).
    /// Request the full form for m by m.
    /// </summary>
    public NumericMatrix<double> GetQ(bool full = false) =>
        new(CopyQ(full), RowCount, full ? RowCount : _tau.Length);

    // For code in the libraries that reads the entries row by row from one array.
    internal double[] CopyQ(bool full = false)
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
    /// Returns the upper trapezoidal R as a new matrix. The default shape is min(m,n) by n.
    /// Request the full form for m by n, including any trailing zero rows.
    /// </summary>
    public NumericMatrix<double> GetR(bool full = false) =>
        new(CopyR(full), full ? RowCount : _tau.Length, ColumnCount);

    internal double[] CopyR(bool full = false)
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

    // Writes the columns of the square R in the order of the input, one after the other. They have the same lengths, and the
    // same angles between them, as the columns of the input.
    internal void CopyRColumns(Span<double> destination)
    {
        destination.Clear();
        for (var j = 0; j < ColumnCount; j++)
        {
            Column(j)[..(j + 1)].CopyTo(destination[(_permutation[j] * ColumnCount)..]);
        }
    }

    /// <summary>
    /// Multiplies a vector of length m by the full Q or its transpose without materializing Q.
    /// The destination may overlap the input.
    /// </summary>
    /// <exception cref="NumericsArgumentException">The vector has the wrong length or a nonfinite entry,
    /// or the destination is too short.</exception>
    /// <exception cref="OverflowException">An entry of the transformed vector exceeds the range of double precision.</exception>
    public void ApplyQ(ReadOnlySpan<double> vector, Span<double> destination, bool transpose = false)
    {
        DenseMatrix.CheckVectors(vector, RowCount, destination, RowCount);
        vector.CopyTo(destination);
        Transform(destination[..RowCount], transpose);
    }

    /// <summary>
    /// Solves a square system or minimizes the residual for a tall full-column-rank system.
    /// Returns n coefficients in the original column order for a right-hand side of length m.
    /// </summary>
    /// <exception cref="NumericsArgumentException">The right-hand side has the wrong length or a nonfinite entry.</exception>
    /// <exception cref="InvalidOperationException">The system is wide or numerically rank deficient.</exception>
    /// <exception cref="OverflowException">An entry of the solution exceeds the range of double precision.</exception>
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

        if (!HasFullRank())
        {
            throw new InvalidOperationException("The matrix is numerically rank deficient.");
        }
    }

    // For at least as many rows as columns.
    internal bool HasFullRank()
    {
        double largest = 0;
        var smallest = double.PositiveInfinity;
        for (var i = 0; i < ColumnCount; i++)
        {
            var diagonal = Math.Abs(Column(i)[i]);
            largest = Math.Max(largest, diagonal);
            smallest = Math.Min(smallest, diagonal);
        }

        return smallest != 0 && smallest / largest > RowCount * DoubleConstants.MachineEpsilon;
    }

    // For a scaled design that passed the rank check, estimate the 1-norm condition
    // number in one pass over R. Solve Rᵀx = s, choosing each sign sᵢ to maximize
    // |xᵢ|. Then ‖x‖∞ ≤ ‖R⁻¹‖₁, and |xᵢ| is at least 1/|Rᵢᵢ| even without growth.
    // See Higham (1987), section 3, https://doi.org/10.1137/1029112.
    internal double EstimateRCondition()
    {
        Span<double> x = ColumnCount <= 128 ? stackalloc double[ColumnCount] : new double[ColumnCount];
        double norm = 0, inverseNorm = 0;
        for (var i = 0; i < ColumnCount; i++)
        {
            var column = Column(i);
            norm = Math.Max(norm, PinnedPrimitives.SumOfMagnitudes<double>(column[..(i + 1)]));
            var sum = PinnedPrimitives.Dot<double>(column[..i], x[..i]);
            x[i] = (-Math.CopySign(1, sum) - sum) / column[i];
            if (!double.IsFinite(x[i]))
            {
                return double.PositiveInfinity;
            }

            inverseNorm = Math.Max(inverseNorm, Math.Abs(x[i]));
        }

        return norm * inverseNorm;
    }

    /// <summary>
    /// Writes the solution in original column order. The destination may overlap the right-hand side.
    /// A diagonal of R within max(m,n) times machine precision of the largest diagonal is treated as zero.
    /// </summary>
    /// <exception cref="NumericsArgumentException">The right-hand side has the wrong length or a nonfinite entry,
    /// or the destination is too short.</exception>
    /// <exception cref="InvalidOperationException">The system is wide or numerically rank deficient.</exception>
    /// <exception cref="OverflowException">An entry of the solution exceeds the range of double precision.</exception>
    public void Solve(ReadOnlySpan<double> rightHandSide, Span<double> destination)
    {
        DenseMatrix.CheckVectors(rightHandSide, RowCount, destination, ColumnCount);
        EnsureSolvable();
        var buffer = ArrayPool<double>.Shared.Rent(RowCount);
        try
        {
            var work = buffer.AsSpan(0, RowCount);
            rightHandSide.CopyTo(work);
            if (TryTransformForSolve(work))
            {
                SolveR(work[..ColumnCount]);
            }
            else
            {
                rightHandSide.CopyTo(work);
                SolveWithExponents(work);
            }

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

    /// <summary>Solves a square system or minimizes each column's residual for a tall full-rank system.</summary>
    /// <remarks>
    /// For an m by n factorization supply m by k right-hand sides and an n by k destination.
    /// Solution rows are in original column order. The matrices must be disjoint, except that
    /// a square solve may overwrite the identical right-hand side view.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The system is wide or numerically rank deficient.</exception>
    /// <exception cref="OverflowException">An entry of the solution exceeds the range of double precision.</exception>
    public void SolveMany(in ReadOnlyTensorSpan<double> rightHandSide, in TensorSpan<double> destination)
    {
        var count = SolvePanels.Validate(rightHandSide, destination, RowCount, ColumnCount);
        EnsureSolvable();
        if (count == 0)
        {
            return;
        }

        // Reflect one complete column at a time using the same scaling as the vector solve.
        // Keep only the leading n entries of each result for the batched substitution.
        var factors = new ReadOnlyTensorSpan<double>(_packed, [ColumnCount, RowCount]);
        var size = checked(RowCount + ColumnCount * Math.Min(count, SolvePanels.MaxWidth));
        var buffer = ArrayPool<double>.Shared.Rent(size);
        try
        {
            var work = buffer.AsSpan(0, RowCount);
            Span<int> retry = stackalloc int[SolvePanels.MaxWidth];
            for (var first = 0; first < count;)
            {
                var width = Math.Min(count - first, SolvePanels.MaxWidth);
                var panel = buffer.AsSpan(RowCount, ColumnCount * width);
                var retries = 0;
                for (var j = 0; j < width; j++)
                {
                    TensorViews.ReadLane(rightHandSide, [0, first + j], 0, work).CopyTo(work);
                    if (!TryTransformForSolve(work))
                    {
                        // Substitute zeros for this column until the other solutions are ready.
                        retry[retries++] = j;
                        work[..ColumnCount].Clear();
                    }

                    for (var i = 0; i < ColumnCount; i++)
                    {
                        panel[i * width + j] = work[i];
                    }
                }

                Triangular.SubstitutePanel(factors, panel, width, Triangle.Lower, transpose: true);
                foreach (var j in retry[..retries])
                {
                    TensorViews.ReadLane(rightHandSide, [0, first + j], 0, work).CopyTo(work);
                    SolveWithExponents(work);
                    for (var i = 0; i < ColumnCount; i++)
                    {
                        panel[i * width + j] = work[i];
                    }
                }

                SolvePanels.Write(panel, destination, first, width, _permutation);
                first += width;
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(buffer);
        }
    }

    // A component of Qᵀb may overflow or lose digits before division by R.
    private bool TryTransformForSolve(Span<double> work)
    {
        try
        {
            return Transform(work, transpose: true, forSolve: true);
        }
        catch (OverflowException)
        {
            return false;
        }
    }

    // Retry the same reflectors with a separate exponent per component. A common scale could erase a
    // small component. Keep each projection exact through the update in case its leading terms cancel.
    private void SolveWithExponents(Span<double> work)
    {
        var exponents = new int[RowCount];
        for (var k = 0; k < ColumnCount; k++)
        {
            if (_tau[k] == 0)
            {
                continue;
            }

            var column = Column(k);
            var projection = new ExactProductSum();
            projection.AddProduct(work[k], 1, exponents[k]);
            for (var i = k + 1; i < RowCount; i++)
            {
                projection.AddProduct(work[i], column[i], exponents[i]);
            }

            projection.Multiply(-_tau[k]);
            for (var i = k; i < RowCount; i++)
            {
                var updated = projection;
                updated.Multiply(i == k ? 1 : column[i]);
                updated.AddProduct(work[i], 1, exponents[i]);
                (work[i], exponents[i]) = updated.GetNormalizedSum();
            }
        }

        var factors = new ReadOnlyTensorSpan<double>(_packed, [ColumnCount, RowCount]);
        Triangular.SubstituteScaledTranspose(factors, work[..ColumnCount], exponents);
    }

    // The leading n by n block of the row-major view stores R transposed in its lower triangle.
    // Callers already checked the rank and supply a vector in pivot order.
    internal void SolveR(Span<double> work, bool transpose = false)
    {
        var factors = new ReadOnlyTensorSpan<double>(_packed, [ColumnCount, RowCount]);
        Triangular.Substitute(factors, work, Triangle.Lower, transpose: !transpose);
    }

    private Span<double> Column(int index) => _packed.AsSpan(index * RowCount, RowCount);

    private bool Transform(Span<double> vector, bool transpose, bool forSolve = false)
    {
        // Q = H_0 H_1 ... H_(k-1). Each reflector is symmetric.
        for (var i = 0; i < _tau.Length; i++)
        {
            if (!Apply(transpose ? i : _tau.Length - 1 - i, vector, forSolve))
            {
                return false;
            }
        }

        return true;
    }

    private bool Apply(int k, Span<double> vector, bool forSolve = false) =>
        Reflect(Column(k)[(k + 1)..], _tau[k], vector[k..], forSolve);

    private void Pivot(int k)
    {
        var best = k;
        double largest = 0;
        for (var j = k; j < ColumnCount; j++)
        {
            // Recompute instead of downdating nearly canceling squared column norms. Drmač and Bujanović show how that can
            // choose the wrong column, https://www.netlib.org/lapack/lawnspdf/lawn176.pdf.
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
        if (x.Length == 1 || VectorKernels.MaxAbs(x[1..]) == 0)
        {
            return 0;
        }

        // Scale by an exact power of two before forming the norm and x[0] - beta. The latter
        // can overflow even when the final diagonal itself fits. Choose the sign to avoid cancellation.
        var exponent = Math.ILogB(VectorKernels.MaxAbs(x));
        Scale(x, -exponent);
        var beta = -Math.CopySign(Math.Sqrt(CompensatedLanes.Dot(x, x)), x[0]);
        var tau = 1 - x[0] / beta;
        PinnedPrimitives.Divide<double>(x[1..], x[0] - beta, x[1..]);
        x[0] = DenseMatrix.CheckResult(Math.ScaleB(beta, exponent));
        return tau;
    }

    // Only a solve can postpone rounding a small result until after division by R.
    private bool Reflect(ReadOnlySpan<double> tail, double tau, Span<double> x, bool forSolve = false)
    {
        if (tau == 0)
        {
            return true;
        }

        // Bring tiny vectors into the normal range before computing the projection.
        var maximum = VectorKernels.MaxAbs(x);
        var exponent = maximum > 0 && maximum < 1e-280 ? Math.ILogB(maximum) : 0;
        if (exponent != 0)
        {
            if (forSolve)
            {
                return false;
            }

            Scale(x, -exponent);
        }

        var projection = tau * (x[0] + CompensatedLanes.Dot(tail, x[1..]));
        var first = x[0] - projection;
        if (forSolve && (double.IsSubnormal(first) ||
            (projection != 0 && Math.Abs(projection) * _smallestReflectorEntry < DoubleConstants.SmallestNormal) ||
            (first == 0 && (double.IsSubnormal(x[0]) || HasTinyProduct(tail, x[1..])))))
        {
            return false;
        }

        if (maximum > 1e280)
        {
            // Scaling the entire vector down could erase small, unrelated coordinates.
            // Scale only an overflowing projection, undoing the scale inside the fused update.
            double multiplier = 1;
            if (!double.IsFinite(projection))
            {
                // ||tail|| <= 1 and tau <= 2, so 20 bits suffice even for int.MaxValue entries.
                multiplier = 1 << 20;
                var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
                sum.Add(x[0] / multiplier);
                for (var i = 0; i < tail.Length; i++)
                {
                    sum.Add(tail[i] * (x[i + 1] / multiplier));
                }

                projection = tau * sum.GetSum();
            }

            x[0] = DenseMatrix.CheckResult(Math.FusedMultiplyAdd(-multiplier, projection, x[0]));
            for (var i = 0; i < tail.Length; i++)
            {
                x[i + 1] = DenseMatrix.CheckResult(Math.FusedMultiplyAdd(-multiplier * tail[i], projection, x[i + 1]));
            }

            return true;
        }

        x[0] = first;
        PinnedPrimitives.FusedMultiplyAdd(tail, -projection, x[1..], x[1..]);
        if (exponent != 0)
        {
            Scale(x, exponent);
        }

        return true;
    }

    // A zero projection can hide a product that rounded to zero. Skip pairs with an actual zero,
    // which are common when the response and reflector have disjoint nonzero entries.
    private static bool HasTinyProduct(ReadOnlySpan<double> tail, ReadOnlySpan<double> values)
    {
        for (var i = 0; i < tail.Length; i++)
        {
            if (tail[i] != 0 && values[i] != 0 && !double.IsNormal(tail[i] * values[i]))
            {
                return true;
            }
        }

        return false;
    }

    private static void Scale(Span<double> vector, int exponent)
    {
        for (var i = 0; i < vector.Length; i++)
        {
            vector[i] = DenseMatrix.CheckResult(Math.ScaleB(vector[i], exponent));
        }
    }
}
