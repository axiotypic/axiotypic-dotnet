// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

// Fraction-free solve for a symmetric positive definite matrix of binary fractions.
// Row i holds the upper triangle starting at column i and a final right-hand side.
internal static class ExactPositiveDefiniteSolve
{
    // Overwrite the right-hand side with the solution numerators and
    // return their common denominator. The input matrix is consumed.
    internal static ExactProductSum Solve(ExactProductSum[][] rows, CancellationToken cancellationToken)
    {
        Eliminate(rows, cancellationToken);
        return SolveFactored(rows, cancellationToken);
    }

    // The upper triangle stores the pivots and factors before each step.
    // Replacing just the last column allows another solve in quadratic time.
    internal static ExactProductSum SolveFactored(ExactProductSum[][] rows, CancellationToken cancellationToken)
    {
        var previous = ExactProductSum.FromFixedPoint(1, 0);
        for (var i = 0; i < rows.Length - 1; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var pivot = rows[i][0];
            for (var j = i + 1; j < rows.Length; j++)
            {
                var product = rows[i][j - i];
                product.Multiply(rows[i][^1]);
                product.Multiply(-1);
                rows[j][^1].Multiply(pivot);
                rows[j][^1].Add(product);
                rows[j][^1].DivideExact(previous);
            }

            previous = pivot;
        }

        // The final pivot is the determinant. Using it as a common denominator
        // makes every division in back substitution exact as well.
        var determinant = rows[^1][0];
        for (var i = rows.Length - 2; i >= 0; i--)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = rows[i];
            var numerator = row[^1];
            numerator.Multiply(determinant);
            for (var j = i + 1; j < rows.Length; j++)
            {
                var product = row[j - i];
                product.Multiply(rows[j][^1]);
                product.Multiply(-1);
                numerator.Add(product);
            }

            numerator.DivideExact(row[0]);
            row[^1] = numerator;
        }

        return determinant;
    }

    // Bareiss elimination replaces each trailing entry by a minor. Dividing
    // by the previous pivot limits growth. Positive definiteness guarantees
    // nonzero leading minors without pivoting.
    private static void Eliminate(ExactProductSum[][] rows, CancellationToken cancellationToken)
    {
        var previous = ExactProductSum.FromFixedPoint(1, 0);
        for (var i = 0; i < rows.Length - 1; i++)
        {
            var pivot = rows[i][0];
            for (var j = i + 1; j < rows.Length; j++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var source = rows[i].AsSpan(j - i);
                var factor = source[0];
                factor.Multiply(-1);
                var row = rows[j];
                for (var k = 0; k < row.Length - 1; k++)
                {
                    var product = source[k];
                    product.Multiply(factor);
                    row[k].Multiply(pivot);
                    row[k].Add(product);
                    row[k].DivideExact(previous);
                }
            }

            previous = pivot;
        }
    }
}
