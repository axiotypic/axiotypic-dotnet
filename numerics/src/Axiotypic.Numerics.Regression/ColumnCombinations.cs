// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Regression;

/// <summary>How to rebuild the columns that a design does not need, and which contrasts that leaves estimable.</summary>
/// <param name="kept">The independent columns.</param>
/// <param name="aliased">The other columns.</param>
/// <param name="exponents">The power of two that scales each column of the design. All other values are on that scale.</param>
/// <param name="factor">
/// R of the QR factorization of the kept columns, by rows. It is empty if every column is independent.
/// </param>
/// <param name="coefficients">For each aliased column, the coefficients of the columns kept before it.</param>
/// <param name="allowances">
/// For each aliased column, the tolerance times its size plus the sizes of the pieces that rebuild it.
/// </param>
internal sealed class ColumnCombinations(int[] kept, int[] aliased, int[] exponents, double[] factor,
    double[][] coefficients, double[] allowances)
{
    public ReadOnlySpan<int> Aliased => aliased;

    /// <summary>Applies the rule for contrasts to the entries of one contrast.</summary>
    // An estimable contrast treats an aliased column as the kept columns do that rebuild it. So its entry there is the
    // sum of its other entries times the coefficients of the combination, apart from rounding. The rounding of the
    // contrast is in proportion to the terms of that sum. The coefficients of the combination have errors too. They
    // move the column by up to about the tolerance times the sizes of the column and its pieces, and so move the sum
    // by up to that times the standard error of the contrast when the residuals have a standard deviation of 1. The
    // origin of the rule is https://github.com/axiotypic/axiotypic-dotnet/issues/50#issuecomment-8039321147.
    public bool IsEstimable(ReadOnlySpan<double> contrast, double tolerance)
    {
        if (aliased.Length == 0 || contrast.IndexOfAnyExcept(0d) < 0)
        {
            return true;
        }

        // A power of two that scales a column scales its entry too. The rule does not depend on the scale of the whole
        // contrast, so bring its largest entry to between 1 and 2. Then no entry overflows.
        var largest = int.MinValue;
        for (var j = 0; j < contrast.Length; j++)
        {
            if (contrast[j] != 0)
            {
                largest = Math.Max(largest, Math.ILogB(contrast[j]) + exponents[j]);
            }
        }

        // Solve Rᵀs = the entries of the kept columns. The size of s is the standard error.
        var rank = kept.Length;
        double[] entries = new double[rank], solution = new double[rank];
        for (var k = 0; k < rank; k++)
        {
            var value = entries[k] = Math.ScaleB(contrast[kept[k]], exponents[kept[k]] - largest);
            for (var l = 0; l < k; l++)
            {
                value -= factor[l * rank + k] * solution[l];
            }

            solution[k] = value / factor[k * rank + k];
        }

        // A design of zeros keeps no column.
        var standardError = rank == 0 ? 0 : DenseMatrix.Norm(solution);
        for (var i = 0; i < aliased.Length; i++)
        {
            var j = aliased[i];
            if (allowances[i] == 0)
            {
                // No data bear on the coefficient of a column of zeros, however small its entry is.
                if (contrast[j] != 0)
                {
                    return false;
                }

                continue;
            }

            var entry = Math.ScaleB(contrast[j], exponents[j] - largest);
            var implied = 0.0;
            var limit = tolerance * Math.Abs(entry) + allowances[i] * standardError;
            for (var k = 0; k < coefficients[i].Length; k++)
            {
                var term = entries[k] * coefficients[i][k];
                implied += term;
                limit += tolerance * Math.Abs(term);
            }

            // Written so that a value out of range, which gives infinity or NaN here, refuses the contrast.
            var mismatch = Math.Abs(entry - implied);
            if (!(mismatch <= limit) || double.IsInfinity(limit))
            {
                return false;
            }
        }

        return true;
    }
}
