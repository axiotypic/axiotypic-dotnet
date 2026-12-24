// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics.Regression;

/// <summary>Applies the rank rule that <see cref="DesignRank"/> documents.</summary>
/// <remarks>
/// The rule and its default tolerance were chosen, with examples, in
/// https://github.com/axiotypic/axiotypic-dotnet/issues/50#issuecomment-8039321147.
/// </remarks>
internal static class AliasedColumnSearch
{
    /// <summary>Finds each column that is a combination of the columns kept before it, and how they rebuild it.</summary>
    /// <param name="design">Finite values, one row for each observation.</param>
    /// <param name="tolerance">The largest share that can be left over in a combination.</param>
    internal static ColumnCombinations Find(in ReadOnlyTensorSpan<double> design, double tolerance)
    {
        var (n, p) = TensorViews.Dimensions(design);
        var limit = Math.Min(n, p);

        // Q holds one orthonormal column for each kept column, and R rebuilds the kept columns from them. A column is
        // worked on in the next free place in Q, so one that is not kept is overwritten. A design with more columns
        // than rows needs one place more than it can keep.
        using var pooledQ = new PooledBuffer<double>(checked(n * Math.Min(n + 1, p)));
        using var pooledR = new PooledBuffer<double>(checked(limit * limit));
        using var pooledSizes = new PooledBuffer<double>(limit);
        using var pooledWeights = new PooledBuffer<double>(limit);
        using var pooledCoefficients = new PooledBuffer<double>(limit);
        var q = pooledQ.Values;
        var r = pooledR.Values;
        var sizes = pooledSizes.Values;

        var kept = new List<int>(limit);
        var aliased = new List<int>();
        var combinations = new List<double[]>();
        var allowances = new List<double>();
        var exponents = new int[p];
        for (var j = 0; j < p; j++)
        {
            var rank = kept.Count;
            var column = q.Slice(rank * n, n);
            TensorViews.ReadLane(design, [0, j], 0, column).CopyTo(column);
            var largest = Math.Abs(TensorPrimitives.MaxMagnitude<double>(column));
            if (largest == 0)
            {
                aliased.Add(j);
                combinations.Add([]);
                allowances.Add(0);
                continue;
            }

            // The answer does not depend on the scale of a column. A power of two does not round, and it keeps the
            // squares in range. TensorPrimitives.ScaleB overflows for a column of subnormal values.
            exponents[j] = -Math.ILogB(largest);
            for (var i = 0; i < n; i++)
            {
                column[i] = Math.ScaleB(column[i], exponents[j]);
            }

            var size = DenseMatrix.Norm(column);
            var weights = pooledWeights.Values[..rank];
            Subtract(q[..(rank * n)], column, weights);
            var left = DenseMatrix.Norm(column);

            var coefficients = pooledCoefficients.Values[..rank];

            // The pieces of nearly dependent columns can be so large that their sum overflows, so multiply each by the
            // tolerance first.
            var allowance = tolerance * size;
            for (var k = rank - 1; k >= 0; k--)
            {
                var row = r.Slice(k * limit, rank);
                coefficients[k] = (weights[k] - TensorPrimitives.Dot<double>(row[(k + 1)..], coefficients[(k + 1)..])) / row[k];
                allowance += tolerance * Math.Abs(coefficients[k]) * sizes[k];
            }

            // As many independent columns as rows can rebuild any other column. The second condition is written so that
            // a coefficient out of range, which gives infinity or NaN here, counts as a combination.
            if (rank == n || !(left > allowance))
            {
                aliased.Add(j);
                combinations.Add(coefficients.ToArray());
                allowances.Add(allowance);
                continue;
            }

            // Row k of R holds the shares of Q's column k.
            for (var k = 0; k < rank; k++)
            {
                r[k * limit + rank] = weights[k];
            }

            r[rank * limit + rank] = left;
            sizes[rank] = size;
            TensorPrimitives.Divide(column, left, column);
            kept.Add(j);
        }

        var factor = Array.Empty<double>();
        if (aliased.Count > 0)
        {
            factor = new double[kept.Count * kept.Count];
            for (var k = 0; k < kept.Count; k++)
            {
                r.Slice(k * limit + k, kept.Count - k).CopyTo(factor.AsSpan(k * kept.Count + k));
            }
        }

        return new ColumnCombinations([.. kept], [.. aliased], exponents, factor, [.. combinations], [.. allowances]);
    }

    // Modified Gram-Schmidt. The rounding errors that one pass leaves grow with the number of rows. In trials with a
    // million rows they reached 3e-12 of a column and its pieces, against 3e-17 after a second pass. For why two are
    // enough, see https://doi.org/10.1016/j.camwa.2005.08.009.
    private static void Subtract(ReadOnlySpan<double> q, Span<double> column, Span<double> weights)
    {
        weights.Clear();
        for (var pass = 0; pass < 2; pass++)
        {
            for (var k = 0; k < weights.Length; k++)
            {
                var direction = q.Slice(k * column.Length, column.Length);
                var share = TensorPrimitives.Dot(direction, column);
                weights[k] += share;
                TensorPrimitives.MultiplyAdd(direction, -share, column, column);
            }
        }
    }
}
