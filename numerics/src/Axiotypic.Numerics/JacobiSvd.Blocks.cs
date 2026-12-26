// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

// Applies many rotations to a tall matrix as one matrix product. A round computes the correlations of the columns,
// finds a small square matrix whose columns have the same correlations and lengths, and runs the ordinary sweeps on
// that. It then applies the product of those rotations to the tall columns. See Novaković (2015), A Hierarchically
// Blocked Jacobi SVD Algorithm for Single and Multiple Graphics Processing Units, https://doi.org/10.1137/140952429.
//
// The correlations only choose the rotations, which act on the columns themselves, and the result must pass the same test
// as after an ordinary sweep. The error of each entry stays in proportion to the size of its row. MinPivot and MaxGrowth
// limit what is lost if columns nearly cancel.
internal static partial class JacobiSvd
{
    private const int MaxRounds = 5;

    // The entries of the tall matrix to multiply at a time, so that they stay in the second level of cache.
    private const int BlockEntries = 1 << 15;
    private const int MinBlockRows = 128;

    // The fewest terms to add before starting another sum. Shorter sums would make the products slower.
    private const int MinTerms = 64;

    // The square root of the machine epsilon. Below this pivot in Factor, a column nearly equals a combination of others,
    // and the products leave rounding errors in the little that remains. The error that this adds to a solution is about
    // the machine epsilon divided by the pivot, so this limits it to about 1.5e-8. A sweep can have no error at all,
    // because it cancels equal entries of two columns exactly if the columns have the same length.
    private const double MinPivot = 1.4901161193847656e-8;

    // If long columns nearly cancel, the product can lose digits of a much shorter one. Relative to the length of each
    // column, the error is at most about the rounding error times the smaller of two numbers: the ratio of the longest
    // column to the shortest, and the reciprocal of the smallest pivot in Factor. Above this limit, use sweeps, which
    // apply each rotation to the columns as they are at that moment and do not lose those digits.
    private const double MaxGrowth = 1000;

    // A smaller or squarer matrix takes less time in ordinary sweeps. Columns of zeros do not count.
    internal static bool IsFasterInBlocks(int rows, int count)
        => count >= 16 ? rows / 2 >= count && (long)rows * count >= 4096 : count >= 8 && rows >= 512;

    // Returns whether the columns pass the convergence test. If they do not, the ordinary sweeps can go on from here. No
    // column can be zero. The right vectors have one column for each norm, and can have more rows than that.
    internal static bool RotateInBlocks(double[] work, int rows, Span<Scaled> norms, Span<double> right,
        double tolerance)
    {
        // There are at least as many rows as columns, so each of these squares fits in an array if the matrix does. All
        // of them together may not.
        var count = norms.Length;
        var square = checked(count * count);
        using var productScratch = new PooledBuffer<double>(square);
        using var smallScratch = new PooledBuffer<double>(square);
        using var rotationScratch = new PooledBuffer<double>(square);
        using var rightScratch = new PooledBuffer<double>(right.Length);
        var products = productScratch.Values;
        var small = smallScratch.Values;
        var rotations = rotationScratch.Values;
        var previous = rightScratch.Values;
        var smallNorms = new Scaled[count];
        var nearlyOrthogonal = false;
        MultiplyBlocks(work, rows, count, [], products);
        for (var round = 0; ; round++)
        {
            var largest = Correlate(products, count);
            if (largest <= tolerance)
            {
                return true;
            }

            // The matrix of correlations of nearly orthogonal columns is close to the identity, so one round leaves only
            // rounding errors. More rounds would not remove those, but a sweep does.
            if (nearlyOrthogonal || round == MaxRounds)
            {
                return false;
            }

            nearlyOrthogonal = largest * count < 0.5;
            var pivot = Factor(products, small, count);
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

            if (!right.IsEmpty)
            {
                var order = right.Length / count;
                right.CopyTo(previous);
                Matrix.MultiplyDisjoint(new ReadOnlyTensorSpan<double>(rotations, [count, count]),
                    new ReadOnlyTensorSpan<double>(previous, [count, order]),
                    new TensorSpan<double>(right, [count, order]), count, order, count, 1, 0);
            }

            MultiplyBlocks(work, rows, count, multipliers, products);
            for (var j = 0; j < count; j++)
            {
                norms[j] = Measure(work.AsSpan(j * rows, rows), smallNorms[j].Exponent);
            }
        }
    }

    // Replaces the columns by their products with the multipliers, if there are any, and writes the products of each
    // pair of the resulting columns.
    //
    // A product adds its terms one after another. In the worst case the error is half of the machine epsilon for each
    // term, relative to the lengths of the two columns. One sum over all of the rows could therefore hide a correlation
    // well above the tolerance, which is the machine epsilon times the square root of the rows. Sums of that many terms,
    // which are then added, keep the worst error close to the tolerance, or to four times that for the fewest rows.
    private static void MultiplyBlocks(double[] work, int rows, int count, ReadOnlySpan<double> multipliers,
        Span<double> products)
    {
        var terms = Math.Max(MinTerms, (int)Math.Sqrt(rows));
        var most = Math.Min(rows, Math.Max(1, Math.Max(MinBlockRows, BlockEntries / count) / terms) * terms);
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
            for (var k = 0; k < length; k += terms)
            {
                var part = Math.Min(terms, length - k);
                Matrix.MultiplyDisjoint(TensorViews.AsMatrix(columns[k..], count, part, length, 1),
                    new ReadOnlyTensorSpan<double>(transposed[(k * count)..], [part, count]),
                    new TensorSpan<double>(products, [count, count]), count, count, part, 1, 1);
            }
        }
    }

    // Divides the products by the lengths of their columns, and returns the largest correlation of two columns.
    private static double Correlate(Span<double> products, int count)
    {
        var lengths = new double[count];
        var largest = 0.0;
        for (var i = 0; i < count; i++)
        {
            lengths[i] = Math.Sqrt(products[i * count + i]);
            for (var j = 0; j < i; j++)
            {
                var correlation = products[i * count + j] / (lengths[i] * lengths[j]);
                products[i * count + j] = products[j * count + i] = correlation;
                largest = Math.Max(largest, Math.Abs(correlation));
            }

            products[i * count + i] = 1;
        }

        return largest;
    }

    // Writes a square matrix in column-major order whose columns have unit length and these correlations. This is the
    // Cholesky factorization with the largest remaining pivot first, except that the columns keep their places. Returns
    // the smallest pivot: the part of the squared length of that column that the columns before it do not explain. Stops
    // at a pivot below MinPivot, because the caller cannot use the matrix then.
    private static double Factor(ReadOnlySpan<double> correlations, Span<double> factor, int count)
    {
        var remaining = new double[count];
        Array.Fill(remaining, 1);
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
                break;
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

    private static double RatioOfLengths(ReadOnlySpan<Scaled> norms)
    {
        var (shortest, longest) = (norms[0], norms[0]);
        foreach (var norm in norms)
        {
            shortest = norm.Ratio(shortest) < 1 ? norm : shortest;
            longest = norm.Ratio(longest) > 1 ? norm : longest;
        }

        return longest.Ratio(shortest);
    }
}
