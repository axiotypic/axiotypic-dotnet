// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Modeling;

/// <summary>Decides whether the rows of a design determine a linear function of its coefficients.</summary>
/// <remarks>
/// They do exactly when the weights of the function are a combination of the rows. Regression makes the same decision for a
/// fit, with factors that it already has. This library cannot use that code, so its tests compare the two.
/// </remarks>
internal static class RowSpace
{
    // Singular values below this share of the largest are rounding. DesignRank in Regression uses the same figure.
    private const double RankTolerance = 1e-13;

    // The rounding that a mismatch can have, relative to the sizes that enter it, and the largest mismatch in any case. Large
    // numbers that differ by little need large weights, which make the limit large too. At 1e-12 the check then accepted
    // estimands that the rows do not determine. At 3e-15 it refused some that thousands of rows do determine.
    private const double Rounding = 1e-14;
    private const double LargestMismatch = 0.01;

    /// <summary>Whether a contrast from <see cref="Contrast.Difference"/> is a combination of some rows of a design.</summary>
    /// <param name="design">The design, with no missing values.</param>
    /// <param name="rows">The positions of the rows to use.</param>
    /// <param name="contrast">A contrast with one row. A row of zeros is not determined, because it states no difference.</param>
    public static bool Contains(DesignMatrix design, ReadOnlySpan<int> rows, Contrast contrast)
    {
        // Solve Xᵀa = c, so that each column of X is an equation. Divide each equation by its largest entry, so that the
        // units of an input do not matter.
        var width = design.ColumnCount;
        if (rows.IsEmpty)
        {
            return false;
        }

        var scales = new double[width];
        foreach (var row in rows)
        {
            var values = design.RowSpan(row);
            for (var j = 0; j < width; j++)
            {
                scales[j] = Math.Max(scales[j], Math.Abs(values[j]));
            }
        }

        var target = contrast.RowSpan(0).ToArray();
        for (var j = 0; j < width; j++)
        {
            if (scales[j] == 0)
            {
                // The column is zero in every row, so the rows say nothing about its coefficient.
                if (target[j] != 0)
                {
                    return false;
                }

                scales[j] = 1;
            }

            target[j] /= scales[j];
        }

        var size = TensorPrimitives.Norm<double>(target);
        if (size == 0 || !double.IsFinite(size))
        {
            return false;
        }

        var equations = new double[checked(width * rows.Length)];
        for (var i = 0; i < rows.Length; i++)
        {
            var values = design.RowSpan(rows[i]);
            for (var j = 0; j < width; j++)
            {
                equations[(j * rows.Length) + i] = values[j] / scales[j];
            }
        }

        var solution = LeastSquares.SolveMinimumNorm<double, double>(
            new ReadOnlyTensorSpan<double>(equations, [width, rows.Length]), target, RankTolerance);

        // A row of the design has a rounding error in proportion to its entries, and the combination multiplies it. The
        // two profiles have errors of their own, which can be large next to a small difference.
        var entries = TensorPrimitives.Norm<double>(equations) * TensorPrimitives.Norm(solution.Coefficients);
        if (contrast.TryGetSourceRows(0, out var first, out var second))
        {
            entries += ScaledNorm(first, scales) + ScaledNorm(second, scales);
        }

        return solution.ResidualNorm <= Math.Min(Rounding * (size + entries), LargestMismatch * size);
    }

    private static double ScaledNorm(ReadOnlySpan<double> row, double[] scales)
    {
        var values = new double[row.Length];
        TensorPrimitives.Divide(row, scales, values);
        return TensorPrimitives.Norm<double>(values);
    }
}
