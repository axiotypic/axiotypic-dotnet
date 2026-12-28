// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

// Applies many rotations to a tall matrix as one matrix product. A round computes the correlations of the columns,
// finds a small square matrix whose columns have the same correlations and lengths, and runs the ordinary sweeps on
// that. It then applies the product of those rotations to the tall columns. See Novaković (2015), A Hierarchically
// Blocked Jacobi SVD Algorithm for Single and Multiple Graphics Processing Units, https://doi.org/10.1137/140952429.
//
// The correlations only choose the rotations. Their rounding errors cost time but not accuracy, because the rotations
// act on the columns themselves, and the result must pass the same test as after an ordinary sweep. The error of each
// entry stays in proportion to the size of its row. MaxGrowth limits the error of each column.
internal static partial class JacobiSvd
{
    private const int MaxRounds = 5;

    // The fewest rows to multiply at a time. See MultiplyBlocks.
    private const int MinBlockRows = 64;

    // The square matrices that a round needs at once, which share one array.
    private const int SquareCount = 3;

    // The most that a round may multiply the relative rounding error by. Above this limit, use sweeps, which apply each
    // rotation to the columns as they are at that moment. The error grows in two ways:
    // - If long columns nearly cancel, the product can lose digits of a much shorter one. Relative to the length of
    //   each column, the error grows by at most about the smaller of two numbers: the ratio of the longest column to
    //   the shortest, and the reciprocal of the smallest pivot in Factor.
    // - If columns of any length nearly cancel, the part that is left loses digits, and a solution can depend on that
    //   part alone. Relative to the columns, its length is the square root of the pivot. A sweep can keep this part
    //   exactly, because a 45-degree rotation cancels equal entries.
    private const double MaxGrowth = 1000;
    private const double MinPivot = 1 / (MaxGrowth * MaxGrowth);

    // A smaller or squarer matrix takes less time in ordinary sweeps. The count leaves out columns of zeros.
    internal static bool IsFasterInBlocks(int rows, int count)
        => count >= 8 && rows / 2 >= count && (long)rows * count >= 4096
            && (long)SquareCount * count * count <= Array.MaxLength;

    // Returns whether the columns pass the convergence test. If they do not, the ordinary sweeps can go on from here.
    internal static bool RotateInBlocks(double[] work, int rows, Scaled[] allNorms, double[]? right, double tolerance)
    {
        // No rotation changes a column of zeros, so the products leave them out.
        var width = allNorms.Length;
        var count = MoveZerosLast(work, rows, allNorms, right);
        var norms = allNorms.AsSpan(0, count);
        var square = checked(count * count);
        using var scratch = new PooledBuffer<double>(checked(SquareCount * square));
        using var vectors = new PooledBuffer<double>(right is null ? 0 : checked(count * width));
        var products = scratch.Values[..square];
        var small = scratch.Values.Slice(square, square);
        var rotations = scratch.Values.Slice(2 * square, square);
        var previous = vectors.Values;
        var smallNorms = new Scaled[count];
        var nearlyOrthogonal = false;
        MultiplyBlocks(work, rows, count, [], products);
        for (var round = 0; ; round++)
        {
            // Both checks finish before this round initializes the rotations to the identity.
            var workspace = rotations[..count];
            var largest = Correlate(products, norms, workspace);
            if (largest <= tolerance)
            {
                return true;
            }

            // The matrix of correlations of nearly orthogonal columns is close to the identity, so one round leaves
            // only rounding errors. More rounds would not remove those, but a sweep does.
            if (nearlyOrthogonal || round == MaxRounds)
            {
                return false;
            }

            nearlyOrthogonal = largest * count < 0.5;
            var pivot = Factor(products, small, workspace);
            if (pivot < MinPivot || (pivot < 1 / MaxGrowth && RatioOfLengths(norms) > MaxGrowth))
            {
                return false;
            }

            for (var j = 0; j < count; j++)
            {
                var column = small.Slice(j * count, count);
                TensorPrimitives.Multiply(column, norms[j].Value, column);
                smallNorms[j] = Measure(column, norms[j].Exponent);
            }

            Jacobi.Identity(rotations, count);
            if (!Sweep(small, count, smallNorms, rotations, Tolerance(count)))
            {
                return false;
            }

            Sort(small, count, smallNorms, rotations);

            // Account for the powers of two of the old and new columns. If a rotation has rounded to zero because the
            // lengths differ by more than a double can hold, a sweep makes up for it.
            var multipliers = small;
            for (var j = 0; j < count; j++)
            {
                for (var k = 0; k < count; k++)
                {
                    multipliers[j * count + k] = Math.ScaleB(rotations[j * count + k],
                        norms[k].Exponent - smallNorms[j].Exponent);
                }
            }

            // Leave the columns as they are rather than write values that are not finite.
            if (!VectorKernels.AllFinite(multipliers))
            {
                return false;
            }

            if (right is not null)
            {
                right.AsSpan(0, previous.Length).CopyTo(previous);
                Matrix.MultiplyDisjoint(new ReadOnlyTensorSpan<double>(rotations, [count, count]),
                    new ReadOnlyTensorSpan<double>(previous, [count, width]),
                    new TensorSpan<double>(right, [count, width]), count, width, count, 1, 0);
            }

            MultiplyBlocks(work, rows, count, multipliers, products);
            for (var j = 0; j < count; j++)
            {
                norms[j] = smallNorms[j].Value == 0 ? default
                    : Measure(work.AsSpan(j * rows, rows), smallNorms[j].Exponent);
            }
        }
    }

    // Moves the columns of zeros behind the others, which keep their order. Returns the number of other columns.
    private static int MoveZerosLast(double[] work, int rows, Scaled[] norms, double[]? right)
    {
        var count = 0;
        for (var j = 0; j < norms.Length; j++)
        {
            if (norms[j].Value == 0)
            {
                continue;
            }

            if (j != count)
            {
                (norms[count], norms[j]) = (norms[j], norms[count]);
                Jacobi.SwapColumns(work, rows, count, j);
                if (right is not null)
                {
                    Jacobi.SwapColumns(right, norms.Length, count, j);
                }
            }

            count++;
        }

        return count;
    }

    // Replaces the columns by their products with the multipliers, if there are any, and writes the products of each
    // pair of the resulting columns.
    //
    // The error of a sum grows with the number of terms, and could hide a correlation far above the tolerance. So add
    // up b rows at a time, and then those sums. For n rows, the error of a correlation is at most about
    // (b + n / b) ε / 2. That is least if b is √n, when it equals the tolerance. Fewer than 64 rows at a time take
    // longer, so a short column can have an error of three or four times its tolerance.
    private static void MultiplyBlocks(double[] work, int rows, int count, ReadOnlySpan<double> multipliers,
        Span<double> products)
    {
        var most = Math.Min(rows, Math.Max(MinBlockRows, (int)Math.Ceiling(Math.Sqrt(rows))));
        using var scratch = new PooledBuffer<double>(checked(2 * most * count));
        products.Clear();
        for (var first = 0; first < rows; first += most)
        {
            var length = Math.Min(most, rows - first);
            var columns = scratch.Values[..(length * count)];
            var transposed = scratch.Values.Slice(most * count, length * count);
            if (!multipliers.IsEmpty)
            {
                Matrix.MultiplyDisjoint(new ReadOnlyTensorSpan<double>(multipliers, [count, count]),
                    TensorViews.AsMatrix(work.AsSpan(first), count, length, rows, 1),
                    new TensorSpan<double>(columns, [count, length]), count, length, count, 1, 0);
            }

            for (var j = 0; j < count; j++)
            {
                var part = work.AsSpan(j * rows + first, length);
                var column = columns.Slice(j * length, length);
                if (multipliers.IsEmpty)
                {
                    part.CopyTo(column);
                }
                else
                {
                    column.CopyTo(part);
                }
            }

            DenseMatrix.Transpose(columns, count, length, transposed);
            Matrix.MultiplyDisjoint(new ReadOnlyTensorSpan<double>(columns, [count, length]),
                new ReadOnlyTensorSpan<double>(transposed, [length, count]),
                new TensorSpan<double>(products, [count, count]), count, count, length, 1, 1);
        }
    }

    // Divides the products by the lengths of their columns, and returns the largest correlation of two columns.
    private static double Correlate(Span<double> products, ReadOnlySpan<Scaled> norms, Span<double> lengths)
    {
        var count = norms.Length;
        var largest = 0.0;
        for (var i = 0; i < count; i++)
        {
            lengths[i] = Math.Sqrt(products[i * count + i]);
            for (var j = 0; j < i; j++)
            {
                var correlation = norms[i].Value == 0 || norms[j].Value == 0 ? 0
                    : products[i * count + j] / (lengths[i] * lengths[j]);
                products[i * count + j] = products[j * count + i] = correlation;
                largest = Math.Max(largest, Math.Abs(correlation));
            }

            products[i * count + i] = 1;
        }

        return largest;
    }

    // Writes a square matrix in column-major order whose columns have unit length and these correlations. This is the
    // Cholesky factorization with the largest remaining pivot first, except that the columns keep their places. Returns
    // the smallest pivot: the part of the squared length of that column that the columns before it do not explain.
    // Stops at a pivot below MinPivot, because the caller then uses sweeps.
    private static double Factor(ReadOnlySpan<double> correlations, Span<double> factor, Span<double> remaining)
    {
        var count = remaining.Length;
        remaining.Fill(1);
        factor.Clear();
        var smallest = 1.0;
        for (var k = 0; k < count; k++)
        {
            var pivot = 0;
            for (var j = 1; j < count; j++)
            {
                if (remaining[j] > remaining[pivot])
                {
                    pivot = j;
                }
            }

            smallest = remaining[pivot];
            if (smallest < MinPivot)
            {
                return smallest;
            }

            remaining[pivot] = double.NegativeInfinity;
            var root = Math.Sqrt(smallest);
            var row = correlations.Slice(pivot * count, count);
            var known = factor.Slice(pivot * count, k);
            factor[pivot * count + k] = root;
            for (var j = 0; j < count; j++)
            {
                if (!double.IsNegativeInfinity(remaining[j]))
                {
                    var column = factor.Slice(j * count, k + 1);
                    var entry = (row[j] - TensorPrimitives.Dot<double>(known, column[..k])) / root;
                    column[k] = entry;
                    remaining[j] -= entry * entry;
                }
            }
        }

        return smallest;
    }

    // Leaves out columns of zeros, which no rotation changes.
    private static double RatioOfLengths(ReadOnlySpan<Scaled> norms)
    {
        Scaled shortest = default, longest = default;
        foreach (var norm in norms)
        {
            if (norm.Value == 0)
            {
                continue;
            }

            if (shortest.Value == 0 || norm.Ratio(shortest) < 1)
            {
                shortest = norm;
            }

            if (longest.Value == 0 || norm.Ratio(longest) > 1)
            {
                longest = norm;
            }
        }

        return longest.Ratio(shortest);
    }
}
