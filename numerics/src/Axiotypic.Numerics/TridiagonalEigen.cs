// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

// Decomposes a symmetric matrix in much less time than the Jacobi method. Reflections reduce the matrix to tridiagonal
// form, A = Q T Qᵀ, and rotations then make T diagonal. See Martin, Reinsch and Wilkinson (1968), Householder's
// Tridiagonalization of a Symmetric Matrix, https://doi.org/10.1007/BF02161841, and Bowdler, Martin, Reinsch and
// Wilkinson (1968), The QR and QL Algorithms for Symmetric Matrices, https://doi.org/10.1007/BF02166681. The reduction
// works in blocks, so that matrix products do half of the work. See Dongarra, Sorensen and Hammarling (1989), Block
// Reduction of Matrices to Condensed Forms for Eigenvalue Computations, https://doi.org/10.1016/0377-0427(89)90367-1.
//
// The errors are small next to the largest eigenvalue. The Jacobi method can do better if the variables have different
// scales, such as a covariance matrix in mixed units: it keeps the error of each entry small next to the scales of its
// row and column. See Demmel and Veselić (1992), Jacobi's Method is More Accurate than QR,
// https://doi.org/10.1137/0613074. Two steps keep most of that accuracy here:
// - The variables are in ascending order of scale, and the reduction starts from the last. A reflection then seldom
//   adds a multiple of a large variable to a small one.
// - The reduction measures how much each reflection can enlarge an error relative to the scales. If that is more than
//   MaxGrowth, the caller must use the Jacobi method.
internal static partial class TridiagonalEigen
{
    // For a smaller matrix the Jacobi method takes less than twice as long, and is more accurate.
    internal const int MinOrder = 16;

    // A reflection acts on both sides, so an error can grow by the square of its growth, and many reflections add up.
    // At this limit, the error of a small eigenvalue of a random covariance matrix was at most about 1e5 times that of
    // the Jacobi method, and usually less than 1e4 times. Few covariance matrices of a high order exceed the limit,
    // even if their variables have very different units.
    private const double MaxGrowth = 16;

    // The smallest scale that is not zero, if the largest is about 1. Products of entries then do not underflow.
    private const double MinScale = 1e-50;

    // Reflections to apply as one matrix product.
    private const int BlockSize = 32;

    // Rows to update at a time in the lower triangle. The product also fills the squares of this size on the diagonal.
    private const int UpdateRows = 64;

    /// <summary>
    /// Writes the ascending eigenvalues and, unless <paramref name="vectors"/> is null, one eigenvector in each row.
    /// </summary>
    /// <returns>
    /// Whether the result is accurate. If it is not, the matrix is unchanged, but the outputs can hold anything.
    /// </returns>
    /// <exception cref="OverflowException">An eigenvalue exceeds the range of double precision.</exception>
    internal static bool TryDecompose(ReadOnlySpan<double> matrix, int n, Span<double> values, double[]? vectors)
    {
        using var buffer = new PooledBuffer<double>(checked(5 * n));
        var scales = buffer.Values[..n];
        var inverseScales = buffer.Values.Slice(n, n);
        var diagonal = buffer.Values.Slice(2 * n, n);
        var off = buffer.Values.Slice(3 * n, n);
        var factors = buffer.Values.Slice(4 * n, n);
        var order = new int[n];
        if (!TryGetScales(matrix, n, scales, order, out var exponent))
        {
            return false;
        }

        for (var i = 0; i < n; i++)
        {
            inverseScales[i] = scales[i] == 0 ? 0 : 1 / scales[i];
        }

        using var work = new PooledBuffer<double>(checked(n * Rotations.GetPackedWidth(n)));
        var unit = Math.ScaleB(1, exponent);
        for (var i = 0; i < n; i++)
        {
            var source = matrix.Slice(order[i] * n, n);
            var row = work.Values.Slice(i * n, i + 1);
            for (var j = 0; j < row.Length; j++)
            {
                row[j] = source[order[j]] * unit;
            }
        }

        if (!Reduce(work.Values, n, scales, inverseScales, diagonal, off, factors))
        {
            return false;
        }

        if (vectors is null)
        {
            if (!Iterate(diagonal, off, default))
            {
                return false;
            }

            diagonal.Sort();
        }
        else
        {
            FormTransposedBasis(work.Values, n, factors, vectors);
            using var angles = new PooledBuffer<double>(checked(2 * Rotations.MaxSweeps * n));
            Rotations.Pack(vectors, n, work.Values);
            if (!Iterate(diagonal, off, new Rotations(work.Values, n, angles.Values)))
            {
                return false;
            }

            var positions = new int[n];
            for (var i = 0; i < n; i++)
            {
                positions[i] = i;
            }

            diagonal.Sort(positions.AsSpan());
            Rotations.Unpack(work.Values, n, positions, order, vectors);
        }

        for (var i = 0; i < n; i++)
        {
            values[i] = DenseMatrix.CheckResult(Math.ScaleB(diagonal[i], -exponent));
        }

        return true;
    }

    // Finds a scale for each variable so that |a[i, j]| <= scale[i] * scale[j] * 2^-exponent, up to a small factor, and
    // the ascending order of the scales. For a covariance matrix they are in proportion to the standard deviations. A
    // zero on the diagonal does not make the scale zero, because the largest entry of the row also limits it.
    private static bool TryGetScales(ReadOnlySpan<double> matrix, int n, Span<double> scales, int[] order,
        out int exponent)
    {
        var maximum = 0.0;
        for (var i = 0; i < n; i++)
        {
            order[i] = i;
            scales[i] = Math.Abs(TensorPrimitives.MaxMagnitude(matrix.Slice(i * n, n)));
            maximum = Math.Max(maximum, scales[i]);
        }

        if (maximum == 0)
        {
            exponent = 0;
            return false;
        }

        // Both this power of two and its reciprocal are normal numbers.
        exponent = Math.Clamp(-Math.ILogB(maximum), -1022, 1022);
        var root = Math.Sqrt(Math.ScaleB(maximum, exponent));
        for (var i = 0; i < n; i++)
        {
            var spread = Math.Sqrt(Math.ScaleB(Math.Abs(matrix[i * n + i]), exponent));
            var scale = Math.Max(spread, Math.ScaleB(scales[i], exponent) / root);
            if (scale < MinScale && scales[i] != 0)
            {
                return false;
            }

            scales[i] = scale;
        }

        scales.Sort(order.AsSpan());
        return true;
    }

    // Reads and overwrites the lower triangle. The reflection I - factors[k] v vᵀ clears row k to the left of off[k - 1].
    // Its vector v replaces the first k entries of the row, and v[k - 1] is 1. Rows k and above then take the update
    // A - v wᵀ - w vᵀ. Within a block, only the row that is next takes the updates of the rows before it.
    private static bool Reduce(Span<double> a, int n, ReadOnlySpan<double> scales, ReadOnlySpan<double> inverseScales,
        Span<double> diagonal, Span<double> off, Span<double> factors)
    {
        using var scratch = new PooledBuffer<double>(checked(4 * BlockSize * n));
        var updates = scratch.Values[..(BlockSize * n)];
        factors[0] = 0;
        for (var last = n; last > 0;)
        {
            var count = Math.Min(BlockSize, last);
            for (var p = 0; p < count; p++)
            {
                var k = last - 1 - p;
                var row = a.Slice(k * n, k + 1);
                for (var q = 0; q < p; q++)
                {
                    var v = a.Slice((last - 1 - q) * n, k + 1);
                    var w = updates.Slice(q * n, k + 1);
                    AddMultiples(w, -v[k], v, -w[k], row);
                }

                diagonal[k] = row[k];
                if (k == 0)
                {
                    break;
                }

                var update = updates.Slice(p * n, k);
                if (!TryReflect(row[..k], scales[k - 1], DoubleConstants.MachineEpsilon * scales[k], inverseScales,
                    update, out off[k - 1], out factors[k]))
                {
                    return false;
                }

                GetUpdate(a, n, last, p, factors[k], updates, update);
            }

            last -= count;
            UpdateLowerTriangle(a, n, last, count, updates, scratch.Values[(BlockSize * n)..]);
        }

        return true;
    }

    // Replaces x with the vector v of a reflection I - factor v vᵀ that clears all of x but its last entry. Returns
    // whether the growth of errors is acceptable.
    private static bool TryReflect(Span<double> x, double scale, double epsilon, ReadOnlySpan<double> inverseScales,
        Span<double> scratch, out double last, out double factor)
    {
        // The Jacobi method treats an entry as zero if it is within a rounding error of zero relative to the scales of
        // its row and column. Here the entry is also the sum of earlier updates, so allow for a few such errors. In a
        // matrix of low rank, such as a smooth kernel, this leaves out most of the rows.
        const int Errors = 8;
        PinnedPrimitives.Multiply(x, inverseScales[..x.Length], scratch);
        if (Math.Abs(TensorPrimitives.MaxMagnitude(scratch)) <= Errors * epsilon)
        {
            x.Clear();
            last = 0;
            factor = 0;
            return true;
        }

        var pivot = x[^1];
        var norm = x.Length == 1 ? 0 : DenseMatrix.Norm(x[..^1]);
        if (norm == 0)
        {
            x.Clear();
            last = pivot;
            factor = 0;
            return true;
        }

        last = -Math.CopySign(double.Hypot(pivot, norm), pivot);
        factor = (last - pivot) / last;
        var divisor = pivot - last;
        PinnedPrimitives.Divide(x[..^1], divisor, x[..^1]);
        x[^1] = 1;
        var growth = Math.Abs(TensorPrimitives.MaxMagnitude(scratch[..^1]) / divisor) * scale;
        return growth <= MaxGrowth;
    }

    // Computes w = factor (A v - (factor vᵀA v / 2) v), where A has the updates of the earlier rows of the block.
    private static void GetUpdate(ReadOnlySpan<double> a, int n, int last, int p, double factor,
        ReadOnlySpan<double> updates, Span<double> update)
    {
        if (factor == 0)
        {
            update.Clear();
            return;
        }

        var k = update.Length;
        var v = a.Slice(k * n, k);
        MultiplySymmetric(a, n, v, update);
        for (var q = 0; q < p; q++)
        {
            var earlier = a.Slice((last - 1 - q) * n, k);
            var w = updates.Slice(q * n, k);
            AddMultiples(earlier, -PinnedPrimitives.Dot(w, v), w, -PinnedPrimitives.Dot(earlier, v), update);
        }

        PinnedPrimitives.Multiply(update, factor, update);
        PinnedPrimitives.MultiplyAddEstimate(v, -0.5 * factor * PinnedPrimitives.Dot<double>(update, v), update, update);
    }

    // Subtracts VᵀW + WᵀV from the first rows, where each reflection of the block gives a row of V and of W.
    private static void UpdateLowerTriangle(Span<double> a, int n, int rows, int count, ReadOnlySpan<double> updates,
        Span<double> scratch)
    {
        if (rows == 0)
        {
            return;
        }

        // Stack V on W for the left factor. The right factor is W, and then V.
        var stacked = scratch[..(3 * count * rows)];
        for (var p = 0; p < count; p++)
        {
            var v = a.Slice((rows + count - 1 - p) * n, rows);
            v.CopyTo(stacked[(p * rows)..]);
            v.CopyTo(stacked[((2 * count + p) * rows)..]);
            updates.Slice(p * n, rows).CopyTo(stacked[((count + p) * rows)..]);
        }

        for (var first = 0; first < rows; first += UpdateRows)
        {
            var end = Math.Min(rows, first + UpdateRows);

            // The constructor rejects a step other than zero along a dimension of length one.
            var target = new TensorSpan<double>(a[(first * n)..], [end - first, end],
                [end - first == 1 ? 0 : n, end == 1 ? 0 : 1]);
            Matrix.MultiplyDisjoint(TensorViews.AsMatrix(stacked[first..], 2 * count, end - first, rows, 1),
                TensorViews.AsMatrix(stacked[(count * rows)..], 2 * count, end, rows, 1), target, end - first, end,
                2 * count, -1, 1, transposeLeft: true);
        }
    }

    // Writes Qᵀ, the product of the reflections in ascending order of their rows.
    private static void FormTransposedBasis(ReadOnlySpan<double> a, int n, ReadOnlySpan<double> factors,
        Span<double> basis)
    {
        Jacobi.Identity(basis, n);
        using var scratch = new PooledBuffer<double>(checked(4 * BlockSize * n + BlockSize * BlockSize));
        var triangle = scratch.Values.Slice(4 * BlockSize * n, BlockSize * BlockSize);
        for (var start = 1; start < n; start += BlockSize)
        {
            var count = Math.Min(BlockSize, n - start);
            var size = start + count - 1;
            var length = count * size;
            var v = scratch.Values[..length];
            var transposed = scratch.Values.Slice(length, length);
            var product = scratch.Values.Slice(2 * length, length);
            var weighted = scratch.Values.Slice(3 * length, length);
            v.Clear();
            for (var p = 0; p < count; p++)
            {
                a.Slice((start + p) * n, start + p).CopyTo(v[(p * size)..]);
            }

            // The product of the reflections of the block is I - Vᵀ S V, with S upper triangular.
            GetTriangle(v, count, size, factors.Slice(start, count), triangle);
            DenseMatrix.Transpose(v, count, size, transposed);
            Matrix.MultiplyDisjoint(TensorViews.AsMatrix(basis, size, size, n, 1),
                new ReadOnlyTensorSpan<double>(transposed, [size, count]),
                new TensorSpan<double>(product, [size, count]), size, count, size, 1, 0);
            Matrix.MultiplyDisjoint(new ReadOnlyTensorSpan<double>(product, [size, count]),
                new ReadOnlyTensorSpan<double>(triangle[..(count * count)], [count, count]),
                new TensorSpan<double>(weighted, [size, count]), size, count, count, 1, 0);
            Matrix.MultiplyDisjoint(new ReadOnlyTensorSpan<double>(weighted, [size, count]),
                new ReadOnlyTensorSpan<double>(v, [count, size]), new TensorSpan<double>(basis, [size, size], [n, 1]),
                size, size, count, -1, 1);
        }
    }

    // See Joffrain, Low, Quintana-Ortí, van de Geijn and Van Zee (2006), Accumulating Householder Transformations,
    // Revisited, Theorem 1, https://doi.org/10.1145/1141885.1141886. They name Schreiber and Van Loan (1989),
    // https://doi.org/10.1137/0910005, as the source of this form.
    private static void GetTriangle(ReadOnlySpan<double> v, int count, int size, ReadOnlySpan<double> factors,
        Span<double> triangle)
    {
        Span<double> products = stackalloc double[BlockSize];
        triangle.Clear();
        for (var j = 0; j < count; j++)
        {
            for (var i = 0; i < j; i++)
            {
                products[i] = PinnedPrimitives.Dot(v.Slice(i * size, size), v.Slice(j * size, size));
            }

            for (var i = 0; i < j; i++)
            {
                triangle[i * count + j] = -factors[j]
                    * PinnedPrimitives.Dot(triangle.Slice(i * count + i, j - i), products[i..j]);
            }

            triangle[j * count + j] = factors[j];
        }
    }

    // Adds x * a + y * b to the destination.
    private static void AddMultiples(ReadOnlySpan<double> x, double a, ReadOnlySpan<double> y, double b,
        Span<double> destination)
    {
        PinnedPrimitives.MultiplyAddEstimate(x, a, destination, destination);
        PinnedPrimitives.MultiplyAddEstimate(y, b, destination, destination);
    }

    // Computes y = A x from the lower triangle of the first rows of A. Each entry to the left of the diagonal counts
    // twice, for its row and for its column, but is read once.
    private static void MultiplySymmetric(ReadOnlySpan<double> a, int n, ReadOnlySpan<double> x, Span<double> y)
    {
        const int Rows = 4;
        Span<double> sums = stackalloc double[Rows];
        y.Clear();
        for (var first = 0; first < x.Length; first += Rows)
        {
            var count = Math.Min(Rows, x.Length - first);
            var block = a.Slice(first * n, (count - 1) * n + first + count);
            sums.Clear();
            var done = 0;
            if (count == Rows)
            {
                done = MultiplyRows(block, n, x[..first], x.Slice(first, Rows), y[..first], sums);
            }

            for (var i = 0; i < count; i++)
            {
                var row = block.Slice(i * n, first + i + 1);
                var factor = x[first + i];
                var sum = sums[i] + row[^1] * factor;
                for (var j = done; j < row.Length - 1; j++)
                {
                    sum += row[j] * x[j];
                    y[j] += row[j] * factor;
                }

                y[first + i] += sum;
            }
        }
    }

    // Adds the products of four rows and x to the sums, and the four rows times their factors to y. Returns the number
    // of columns that fill whole vectors.
    private static int MultiplyRows(ReadOnlySpan<double> rows, int step, ReadOnlySpan<double> x,
        ReadOnlySpan<double> factors, Span<double> y, Span<double> sums)
    {
        var input = AsVectors(x);
        var row0 = AsVectors(rows)[..input.Length];
        var row1 = AsVectors(rows[step..])[..input.Length];
        var row2 = AsVectors(rows[(2 * step)..])[..input.Length];
        var row3 = AsVectors(rows[(3 * step)..])[..input.Length];
        var output = AsVectors(y)[..input.Length];
        var factor0 = new Vector<double>(factors[0]);
        var factor1 = new Vector<double>(factors[1]);
        var factor2 = new Vector<double>(factors[2]);
        var factor3 = new Vector<double>(factors[3]);
        var sum0 = Vector<double>.Zero;
        var sum1 = Vector<double>.Zero;
        var sum2 = Vector<double>.Zero;
        var sum3 = Vector<double>.Zero;
        for (var j = 0; j < input.Length; j++)
        {
            sum0 = Vector.MultiplyAddEstimate(row0[j], input[j], sum0);
            sum1 = Vector.MultiplyAddEstimate(row1[j], input[j], sum1);
            sum2 = Vector.MultiplyAddEstimate(row2[j], input[j], sum2);
            sum3 = Vector.MultiplyAddEstimate(row3[j], input[j], sum3);
            var total = Vector.MultiplyAddEstimate(row0[j], factor0, output[j]);
            total = Vector.MultiplyAddEstimate(row1[j], factor1, total);
            total = Vector.MultiplyAddEstimate(row2[j], factor2, total);
            output[j] = Vector.MultiplyAddEstimate(row3[j], factor3, total);
        }

        sums[0] += Vector.Sum(sum0);
        sums[1] += Vector.Sum(sum1);
        sums[2] += Vector.Sum(sum2);
        sums[3] += Vector.Sum(sum3);
        return input.Length * Vector<double>.Count;
    }

    // Views the whole vectors at the start of the values.
    private static Span<Vector<double>> AsVectors(Span<double> values)
    {
        // SAFETY: a vector is adjacent doubles that can hold any bits. The view keeps the bounds and the lifetime.
        unsafe
        {
            return MemoryMarshal.Cast<double, Vector<double>>(values);
        }
    }

    private static ReadOnlySpan<Vector<double>> AsVectors(ReadOnlySpan<double> values)
    {
        // SAFETY: as above.
        unsafe
        {
            return MemoryMarshal.Cast<double, Vector<double>>(values);
        }
    }
}
