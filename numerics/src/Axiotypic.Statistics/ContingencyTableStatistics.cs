// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics;

/// <summary>
/// Measures how strongly the rows and columns of a table of counts go together. A table of counts, also called a
/// contingency table or a cross-tabulation, holds how many observations fall in each pair of categories.
/// </summary>
/// <remarks>
/// The methods need the counts themselves, and not percentages, but the counts can be weighted and need not be whole.
/// Each observation counts once. A missing count or positive infinity makes the result NaN. A negative count throws.
/// To test for independence, use <see cref="ChiSquaredTest.Independence{T}(ReadOnlyNumericMatrix{T}, bool)"/>.
/// </remarks>
public static partial class ContingencyTableStatistics
{
    /// <summary>Gets the phi coefficient of a table with two rows and two columns, from -1 to 1.</summary>
    /// <remarks>
    /// This is the Pearson correlation of the row and the column, with each numbered 0 and 1. It is above 0 if the
    /// top left cell holds more observations than the totals of its row and column would give it by chance. Exchanging
    /// the rows or the columns changes the sign. It can reach 1 only if the two variables split the observations in the
    /// same proportions. The result is NaN if a row or a column is all zeros.
    /// </remarks>
    /// <param name="observed">The number of observations in each cell. It has two rows and two columns.</param>
    /// <exception cref="NumericsArgumentException">The table does not have two rows and two columns, or a count is
    /// negative.</exception>
    public static double Phi<T>(ReadOnlyNumericMatrix<T> observed)
        where T : struct, INumber<T>
    {
        return Phi(ExactCounts.Read(new CountTable<T>(observed), isTwoByTwo: true));
    }

    /// <inheritdoc cref="Phi{T}(ReadOnlyNumericMatrix{T})"/>
    public static double Phi<T>(NumericMatrix<T> observed)
        where T : struct, INumber<T>
    {
        return Phi((ReadOnlyNumericMatrix<T>)observed);
    }

    /// <inheritdoc cref="Phi{T}(ReadOnlyNumericMatrix{T})"/>
    [OverloadResolutionPriority(-1)]
    public static double Phi<T>(ReadOnlyTensorSpan<T> observed)
        where T : struct, INumber<T>
    {
        return Phi(ExactCounts.Read(new CountTable<T>(observed), isTwoByTwo: true));
    }

    /// <inheritdoc cref="Phi{T}(ReadOnlyNumericMatrix{T})"/>
    [OverloadResolutionPriority(-1)]
    public static double Phi<T>(TensorSpan<T> observed)
        where T : struct, INumber<T>
    {
        return Phi(observed.AsReadOnlyTensorSpan());
    }

    /// <summary>Gets Cramér's V, the strength of the association between two sets of categories, from 0 to 1.</summary>
    /// <remarks>
    /// <para>
    /// This is 0 if the row says nothing about the column, and 1 if the two go together as closely as the numbers of
    /// rows and columns allow. It has no sign, and the order of the categories does not matter. For two rows and two
    /// columns it is the size of <see cref="Phi{T}(ReadOnlyNumericMatrix{T})"/>. It is the square root of the
    /// chi-squared statistic, without a continuity correction, over n(k - 1). Here n is the total count, and k is the
    /// number of rows or of columns, whichever is smaller.
    /// </para>
    /// <para>
    /// The result is NaN if a row or a column is all zeros, because it depends on whether that counts as a category.
    /// Leave it out if it does not. Small samples tend to overstate the strength of the association.
    /// </para>
    /// </remarks>
    /// <param name="observed">The number of observations in each cell. It needs at least two rows and two
    /// columns.</param>
    /// <exception cref="NumericsArgumentException">The table has fewer than two rows or columns, or a count is
    /// negative.</exception>
    public static double CramersV<T>(ReadOnlyNumericMatrix<T> observed)
        where T : struct, INumber<T>
    {
        return CramersV(ExactCounts.Read(new CountTable<T>(observed)));
    }

    /// <inheritdoc cref="CramersV{T}(ReadOnlyNumericMatrix{T})"/>
    public static double CramersV<T>(NumericMatrix<T> observed)
        where T : struct, INumber<T>
    {
        return CramersV((ReadOnlyNumericMatrix<T>)observed);
    }

    /// <inheritdoc cref="CramersV{T}(ReadOnlyNumericMatrix{T})"/>
    [OverloadResolutionPriority(-1)]
    public static double CramersV<T>(ReadOnlyTensorSpan<T> observed)
        where T : struct, INumber<T>
    {
        return CramersV(ExactCounts.Read(new CountTable<T>(observed)));
    }

    /// <inheritdoc cref="CramersV{T}(ReadOnlyNumericMatrix{T})"/>
    [OverloadResolutionPriority(-1)]
    public static double CramersV<T>(TensorSpan<T> observed)
        where T : struct, INumber<T>
    {
        return CramersV(observed.AsReadOnlyTensorSpan());
    }

    /// <summary>
    /// Gets the mutual information of the row and the column of an observation, in natural logarithms.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is how much knowing the row reduces the uncertainty about the column, or the other way around. It is in
    /// nats, because it uses natural logarithms. Divide it by the natural logarithm of 2 for bits. It is 0 if the row
    /// and the column are independent. It cannot exceed the uncertainty (entropy) of either variable.
    /// For example, if two equally common rows perfectly predict two equally common columns, the result is one bit.
    /// </para>
    /// <para>
    /// The shares of the observations take the place of the probabilities, so small samples tend to overstate the
    /// information. A row or column that is all zeros changes nothing. If all the counts are in one row or one column
    /// the result is 0, and if they are all zero it is NaN.
    /// </para>
    /// </remarks>
    /// <param name="observed">The number of observations in each cell. It needs at least two rows and two
    /// columns.</param>
    /// <exception cref="NumericsArgumentException">The table has fewer than two rows or columns, or a count is
    /// negative.</exception>
    public static double MutualInformation<T>(ReadOnlyNumericMatrix<T> observed)
        where T : struct, INumber<T>
    {
        return MutualInformation(ExactCounts.Read(new CountTable<T>(observed)));
    }

    /// <inheritdoc cref="MutualInformation{T}(ReadOnlyNumericMatrix{T})"/>
    public static double MutualInformation<T>(NumericMatrix<T> observed)
        where T : struct, INumber<T>
    {
        return MutualInformation((ReadOnlyNumericMatrix<T>)observed);
    }

    /// <inheritdoc cref="MutualInformation{T}(ReadOnlyNumericMatrix{T})"/>
    [OverloadResolutionPriority(-1)]
    public static double MutualInformation<T>(ReadOnlyTensorSpan<T> observed)
        where T : struct, INumber<T>
    {
        return MutualInformation(ExactCounts.Read(new CountTable<T>(observed)));
    }

    /// <inheritdoc cref="MutualInformation{T}(ReadOnlyNumericMatrix{T})"/>
    [OverloadResolutionPriority(-1)]
    public static double MutualInformation<T>(TensorSpan<T> observed)
        where T : struct, INumber<T>
    {
        return MutualInformation(observed.AsReadOnlyTensorSpan());
    }

    private static double Phi(ExactCounts? table)
    {
        if (table is null)
        {
            return double.NaN;
        }

        var margins = table.Rows[0] * table.Rows[1] * table.Columns[0] * table.Columns[1];

        if (margins.IsZero)
        {
            return double.NaN;
        }

        var difference = (table[0, 0] * table[1, 1]) - (table[0, 1] * table[1, 0]);
        return difference.Sign * ExactUnits.Divide(difference * difference, margins, squareRoot: true);
    }

    private static double CramersV(ExactCounts? table)
    {
        if (table is null || table.Rows.Contains(BigInteger.Zero) || table.Columns.Contains(BigInteger.Zero))
        {
            return double.NaN;
        }

        if (table.Rows.Length == 2 && table.Columns.Length == 2)
        {
            return Math.Abs(Phi(table));
        }

        // The chi-squared statistic over the total is a sum of squares. A square can be too small for a double when V is
        // not, so take the roots first and divide them by the largest.
        var roots = new double[table.Rows.Length * table.Columns.Length];
        var squaredTotal = table.Total * table.Total;

        for (var row = 0; row < table.Rows.Length; row++)
        {
            for (var column = 0; column < table.Columns.Length; column++)
            {
                var product = table.Rows[row] * table.Columns[column];
                var distance = (table[row, column] * table.Total) - product;
                roots[(row * table.Columns.Length) + column] =
                    ExactUnits.Divide(distance * distance, squaredTotal * product, squareRoot: true);
            }
        }

        var largest = roots.Max();

        if (largest == 0.0)
        {
            return 0.0;
        }

        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);

        foreach (var root in roots)
        {
            var part = root / largest;
            sum.Add(part * part);
        }

        // Rounding can take a perfect association just above one.
        var categories = Math.Min(table.Rows.Length, table.Columns.Length);
        return Math.Min(1.0, largest * Math.Sqrt(sum.GetSum() / (categories - 1)));
    }

    private static double MutualInformation(ExactCounts? table)
    {
        if (table is null || table.Total.IsZero)
        {
            return double.NaN;
        }

        // The usual sum of p ln(p / q), where p is the share of a cell and q the product of the shares of its row and
        // column, has terms of both signs that nearly cancel in a weak association. The shares and the products both
        // add up to one, so adding q - p to each term changes nothing, and then none is negative.
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        var squaredTotal = table.Total * table.Total;

        // A share can round to zero even when its product with a logarithm fits. If a unit of q can be subnormal,
        // scale both shares by the same power of two until the terms have been added.
        var shift = squaredTotal.GetBitLength() > 1022 ? Scaled.SplitExponent : 0;

        for (var row = 0; row < table.Rows.Length; row++)
        {
            for (var column = 0; column < table.Columns.Length; column++)
            {
                sum.Add(GetInformation(table, row, column, squaredTotal, shift));
            }
        }

        return Math.ScaleB(sum.GetSum(), -shift);
    }

    /// <summary>Gets p ln(p / q) + q - p for a cell, times two to the given power.</summary>
    private static double GetInformation(ExactCounts table, int row, int column, BigInteger squaredTotal, int shift)
    {
        var product = table.Rows[row] * table.Columns[column];
        var scaled = table[row, column] * table.Total;
        var ratio = scaled.IsZero ? double.PositiveInfinity : ExactUnits.Divide(product, scaled);

        // Take out the larger of p and q, because the smaller can be too small for a double.
        if (ratio > 1.0)
        {
            var expected = ExactUnits.Divide(product << shift, squaredTotal);
            return double.IsPositiveInfinity(ratio)
                ? expected
                : expected * (GammaFunctions.Deviance(ExactUnits.Divide(product - scaled, scaled), ratio) / ratio);
        }

        var share = ExactUnits.Divide(table[row, column] << shift, table.Total);

        // Here q / p is too small for a double, or has lost digits. Next to its logarithm it is nothing.
        return ratio < 1e-300
            ? share * (BigInteger.Log(scaled) - BigInteger.Log(product) - 1.0)
            : share * GammaFunctions.Deviance(ExactUnits.Divide(product - scaled, scaled), ratio);
    }

    /// <summary>
    /// Holds the counts and their totals as whole numbers of one unit, so that products and differences are exact.
    /// </summary>
    internal sealed class ExactCounts
    {
        private readonly BigInteger[] _cells;

        private ExactCounts(BigInteger[] cells, BigInteger perOne, int rows, int columns)
        {
            _cells = cells;
            PerOne = perOne;
            Rows = new BigInteger[rows];
            Columns = new BigInteger[columns];

            for (var i = 0; i < cells.Length; i++)
            {
                Rows[i / columns] += cells[i];
                Columns[i % columns] += cells[i];
                Total += cells[i];
            }
        }

        /// <summary>Gets the total of each row.</summary>
        public BigInteger[] Rows { get; }

        /// <summary>Gets the total of each column.</summary>
        public BigInteger[] Columns { get; }

        public BigInteger Total { get; }

        /// <summary>Gets the number of units in one observation.</summary>
        public BigInteger PerOne { get; }

        public BigInteger this[int row, int column] => _cells[(row * Columns.Length) + column];

        /// <summary>Reads a table, or returns <see langword="null"/> if a count is missing or infinite.</summary>
        public static ExactCounts? Read<T>(CountTable<T> observed, bool isTwoByTwo = false)
            where T : struct, INumber<T>
        {
            var (rows, columns) = (observed.RowCount, observed.ColumnCount);

            if (rows < 2 || columns < 2)
            {
                throw new NumericsArgumentException("Expected at least two rows and two columns.", nameof(observed));
            }

            if (isTwoByTwo && (rows > 2 || columns > 2))
            {
                throw new NumericsArgumentException("Expected two rows and two columns.", nameof(observed));
            }

            var values = new T[checked(rows * columns)];
            var isFinite = true;

            for (var i = 0; i < values.Length; i++)
            {
                values[i] = observed[i / columns, i % columns];
                isFinite &= T.IsFinite(values[i]);

                if (values[i] < T.Zero)
                {
                    throw new NumericsArgumentException("A count cannot be negative.", nameof(observed));
                }
            }

            if (!isFinite)
            {
                return null;
            }

            if (ExactUnits<T>.IsExact)
            {
                return Create(values, rows, columns);
            }

            // Only a double can read the caller's own type and a few others.
            var doubles = Array.ConvertAll(values, NumericsNumberHelper.ConvertInputChecked<T, double>);
            return Array.TrueForAll(doubles, double.IsFinite)
                ? Create(doubles, rows, columns)
                : null;
        }

        private static ExactCounts Create<T>(T[] values, int rows, int columns)
            where T : struct, INumberBase<T>
        {
            var units = new ExactUnits<T>(values);
            return new ExactCounts(Array.ConvertAll(values, units.Count), units.PerOne, rows, columns);
        }
    }
}
