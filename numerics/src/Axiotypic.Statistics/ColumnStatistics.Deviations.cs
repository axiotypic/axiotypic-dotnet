// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics;

public static partial class ColumnStatistics
{
    /// <summary>
    /// Factors how far each value lies from the mean of its column as Q times R, after dividing column j by its scale
    /// times two to the power of its exponent.
    /// </summary>
    /// <remarks>
    /// R gives the sample covariance without Q. For columns j and k in the order of the factorization, it is the dot
    /// product of columns j and k of R, times the two scales and powers of two, divided by the number of rows minus
    /// one. Forming the covariance first would square the condition number, and lose half the digits of columns that
    /// nearly determine each other.
    /// </remarks>
    /// <param name="observations">The values before their conversion to <see cref="double"/>. The rounding of both
    /// types counts when this decides whether one column determines another.</param>
    /// <param name="values">The same values as a <see cref="double"/>, all finite, one column after the other.</param>
    /// <param name="rows">The length of a column, which is more than the number of columns.</param>
    /// <param name="count">The number of columns.</param>
    /// <param name="name">The parameter to name in an exception.</param>
    /// <exception cref="NumericsArgumentException">The values of a column are all the same, or the other columns
    /// determine it, to within rounding.</exception>
    internal static (QrFactorization Factor, double[] Scales, int[] Exponents) FactorDeviations<T>(
        in ReadOnlyTensorSpan<T> observations, ReadOnlySpan<double> values, int rows, int count, string name)
        where T : struct, INumber<T>
    {
        using var buffer = RentColumnBuffer(rows, count);
        var table = new CenteredColumns(buffer.Values, rows, count, measureRoundings: true);
        table.FillConverted(observations, values);
        var scales = new double[count];

        for (var i = 0; i < count; i++)
        {
            var column = table[i];
            var length = PinnedPrimitives.Norm<double>(column);
            var error = GetError(table, i);

            // Rounding could account for all of the differences between the values.
            if (length == 0.0 || error >= 1.0)
            {
                throw new NumericsArgumentException(
                    $"Column {i}, counting from zero, has the same value in every row, to within rounding. " +
                    "Leave it out.", name);
            }

            // As for partial correlations, a length of one is then the most that rounding can leave of any column.
            scales[i] = length * error;
            PinnedPrimitives.Divide(column, scales[i], column);
        }

        var factor = QrFactorization.Create(table.AsTensor(), pivotColumns: true);
        var r = factor.CopyR();

        for (var i = 0; i < count; i++)
        {
            if (Math.Abs(r[(i * count) + i]) <= 1.0)
            {
                throw new NumericsArgumentException(
                    $"Column {factor.ColumnPermutation[i]}, counting from zero, is a weighted sum of other columns " +
                    "plus a constant, to within rounding. Leave out columns that others determine.", name);
            }
        }

        return (factor, scales, table.Exponents);
    }
}
