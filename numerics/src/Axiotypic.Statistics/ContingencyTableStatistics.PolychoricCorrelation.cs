// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Optimization;

namespace Axiotypic.Statistics;

public static partial class ContingencyTableStatistics
{
    // The largest inverse hyperbolic tangent to search. The correlation is then within 4e-15 of 1. Far beyond it, the
    // logarithm of a small probability is too large for a double to hold its differences.
    private const double SearchLimit = 17.0;

    private static readonly ScalarSolverOptions s_solverOptions =
        new() { AbsoluteTolerance = 1e-15, RelativeTolerance = 4e-16 };

    /// <summary>Gets the tetrachoric correlation of a table with two rows and two columns, from -1 to 1.</summary>
    /// <remarks>
    /// <para>
    /// The model assumes that two measurements have a joint normal distribution. Each splits into two categories
    /// at a threshold, such as a passing score. The result estimates the correlation between the measurements.
    /// It depends on this assumption and is usually further from 0 than <see cref="Phi{T}(ReadOnlyNumericMatrix{T})"/>.
    /// Exchanging the rows or the columns changes its sign.
    /// </para>
    /// <para>
    /// One zero in the table, or two on a diagonal, make the result 1 or -1. Some programs first add a half to a zero
    /// count, which gives another number. The result is NaN if a row or a column is all zeros.
    /// </para>
    /// </remarks>
    /// <param name="observed">The number of observations in each cell. It has two rows and two columns.</param>
    /// <exception cref="NumericsArgumentException">The table does not have two rows and two columns, or a count is
    /// negative.</exception>
    public static double TetrachoricCorrelation<T>(ReadOnlyNumericMatrix<T> observed)
        where T : struct, INumber<T>
    {
        return PolychoricCorrelation(ExactCounts.Read(new CountTable<T>(observed), isTwoByTwo: true));
    }

    /// <inheritdoc cref="TetrachoricCorrelation{T}(ReadOnlyNumericMatrix{T})"/>
    public static double TetrachoricCorrelation<T>(NumericMatrix<T> observed)
        where T : struct, INumber<T>
    {
        return TetrachoricCorrelation((ReadOnlyNumericMatrix<T>)observed);
    }

    /// <inheritdoc cref="TetrachoricCorrelation{T}(ReadOnlyNumericMatrix{T})"/>
    [OverloadResolutionPriority(-1)]
    public static double TetrachoricCorrelation<T>(ReadOnlyTensorSpan<T> observed)
        where T : struct, INumber<T>
    {
        return PolychoricCorrelation(ExactCounts.Read(new CountTable<T>(observed), isTwoByTwo: true));
    }

    /// <inheritdoc cref="TetrachoricCorrelation{T}(ReadOnlyNumericMatrix{T})"/>
    [OverloadResolutionPriority(-1)]
    public static double TetrachoricCorrelation<T>(TensorSpan<T> observed)
        where T : struct, INumber<T>
    {
        return TetrachoricCorrelation(observed.AsReadOnlyTensorSpan());
    }

    /// <summary>Gets the polychoric correlation of a table of ordered categories, from -1 to 1.</summary>
    /// <remarks>
    /// <para>
    /// The categories must be in order, from low to high, in both the rows and the columns.
    /// The model assumes that two unobserved measurements have a joint normal distribution. Each answer, such as
    /// “disagree” or “agree,” represents an interval of one measurement. The estimate describes the correlation
    /// between the underlying measurements.
    /// For two rows and two columns it is
    /// <see cref="TetrachoricCorrelation{T}(ReadOnlyNumericMatrix{T})"/>.
    /// </para>
    /// <para>
    /// The estimate has the two steps of <see href="https://doi.org/10.1007/BF02296207">Olsson (1979)</see>. The totals
    /// of the rows and columns give the limits between the categories. The correlation is then the one with the highest
    /// likelihood for those limits. A program that estimates the limits and the correlation together gives a slightly
    /// different number.
    /// </para>
    /// <para>
    /// A row or column that is all zeros changes nothing. The result is 1 if no observation is above another in the
    /// rows and below it in the columns, and -1 in the opposite case. It is NaN if all the counts are in one row or one
    /// column.
    /// </para>
    /// </remarks>
    /// <param name="observed">The number of observations in each cell. It needs at least two rows and two columns, in
    /// order.</param>
    /// <exception cref="NumericsArgumentException">The table has fewer than two rows or columns, or a count is
    /// negative.</exception>
    public static double PolychoricCorrelation<T>(ReadOnlyNumericMatrix<T> observed)
        where T : struct, INumber<T>
    {
        return PolychoricCorrelation(ExactCounts.Read(new CountTable<T>(observed)));
    }

    /// <inheritdoc cref="PolychoricCorrelation{T}(ReadOnlyNumericMatrix{T})"/>
    public static double PolychoricCorrelation<T>(NumericMatrix<T> observed)
        where T : struct, INumber<T>
    {
        return PolychoricCorrelation((ReadOnlyNumericMatrix<T>)observed);
    }

    /// <inheritdoc cref="PolychoricCorrelation{T}(ReadOnlyNumericMatrix{T})"/>
    [OverloadResolutionPriority(-1)]
    public static double PolychoricCorrelation<T>(ReadOnlyTensorSpan<T> observed)
        where T : struct, INumber<T>
    {
        return PolychoricCorrelation(ExactCounts.Read(new CountTable<T>(observed)));
    }

    /// <inheritdoc cref="PolychoricCorrelation{T}(ReadOnlyNumericMatrix{T})"/>
    [OverloadResolutionPriority(-1)]
    public static double PolychoricCorrelation<T>(TensorSpan<T> observed)
        where T : struct, INumber<T>
    {
        return PolychoricCorrelation(observed.AsReadOnlyTensorSpan());
    }

    private static double PolychoricCorrelation(ExactCounts? table)
    {
        if (table is null)
        {
            return double.NaN;
        }

        var (rises, falls) = GetDirections(table);

        if (!rises || !falls)
        {
            // With no pair of observations in the opposite order, the table is the one that a correlation of exactly 1
            // or -1 gives for these totals. With no pair in either order, there is one row or one column.
            return rises ? 1.0 : falls ? -1.0 : double.NaN;
        }

        var cells = GetCells(table, isReversed: false);
        var slope = GetSlope(cells, 0.0);

        if (slope == 0.0)
        {
            return 0.0;
        }

        // Reversing the columns changes the sign, so search only above zero.
        if (slope < 0.0)
        {
            cells = GetCells(table, isReversed: true);
        }

        // Search the inverse hyperbolic tangent, which has no upper limit. The likelihood falls in the end, because
        // some pair of observations is in the opposite order.
        var sign = slope < 0.0 ? -1.0 : 1.0;
        var (low, high) = (0.0, 0.5);

        while (GetSlope(cells, high) > 0.0)
        {
            // Tiny weights can put the highest likelihood beyond the limit.
            if (high == SearchLimit)
            {
                return sign;
            }

            (low, high) = (high, Math.Min(2.0 * high, SearchLimit));
        }

        // Adding zero turns -0 into 0.
        return (sign * Math.Tanh(RootFinding.Brent(z => GetSlope(cells, z), low, high, s_solverOptions).X)) + 0.0;
    }

    /// <summary>
    /// Gets whether two observations are in the same order in the rows and columns, and in opposite ones.
    /// </summary>
    private static (bool Rises, bool Falls) GetDirections(ExactCounts table)
    {
        var (rises, falls) = (false, false);
        var (firstAbove, lastAbove) = (int.MaxValue, int.MinValue);

        for (var row = 0; row < table.Rows.Length; row++)
        {
            var (first, last) = (int.MaxValue, int.MinValue);

            for (var column = 0; column < table.Columns.Length; column++)
            {
                if (!table[row, column].IsZero)
                {
                    first = Math.Min(first, column);
                    last = column;
                }
            }

            rises |= firstAbove < last;
            falls |= lastAbove > first;
            firstAbove = Math.Min(firstAbove, first);
            lastAbove = Math.Max(lastAbove, last);
        }

        return (rises, falls);
    }

    private static List<(NormalRectangle Range, double Share)> GetCells(ExactCounts table, bool isReversed)
    {
        var rows = GetLimits(table.Rows, table.Total);
        var columns = GetLimits(table.Columns, table.Total);
        var cells = new List<(NormalRectangle, double)>();

        for (var row = 0; row < table.Rows.Length; row++)
        {
            for (var column = 0; column < table.Columns.Length; column++)
            {
                var (lowRow, highRow) = GetRange(rows, row);
                var (low, high) = GetRange(columns, column);

                // A range is still empty if its share of the counts is too small for a double.
                if (!table[row, column].IsZero && lowRow < highRow && low < high)
                {
                    var range = isReversed
                        ? new NormalRectangle(lowRow, highRow, -high, -low)
                        : new NormalRectangle(lowRow, highRow, low, high);
                    cells.Add((range, ExactUnits.Divide(table[row, column], table.Total)));
                }
            }
        }

        return cells;
    }

    /// <summary>
    /// Gets the range of a category. The limits of a tiny share can round to the same number. Any narrow range there
    /// then gives the same slope of the likelihood, because the slope is of a logarithm.
    /// </summary>
    private static (double Low, double High) GetRange(double[] limits, int category)
    {
        var (low, high) = (limits[category], limits[category + 1]);
        return (low, low == high ? low + (1e-15 * (1.0 + Math.Abs(low))) : high);
    }

    /// <summary>Gets the limits that cut a standard normal distribution into these shares.</summary>
    private static double[] GetLimits(BigInteger[] counts, BigInteger total)
    {
        var limits = new double[counts.Length + 1];
        var below = BigInteger.Zero;
        limits[0] = double.NegativeInfinity;
        limits[^1] = double.PositiveInfinity;

        for (var i = 0; i < counts.Length - 1; i++)
        {
            below += counts[i];
            var above = total - below;

            // The quantile keeps more digits for a small probability than for one near 1.
            limits[i + 1] = below < above
                ? -NormalFunctions.UpperQuantile(ExactUnits.Divide(below, total))
                : NormalFunctions.UpperQuantile(ExactUnits.Divide(above, total));
        }

        return limits;
    }

    /// <summary>
    /// Gets the slope of the mean log likelihood at a point <paramref name="z"/> that is not negative, where the
    /// correlation is the hyperbolic tangent of it.
    /// </summary>
    private static double GetSlope(List<(NormalRectangle Range, double Share)> cells, double z)
    {
        var sum = 0.0;

        foreach (var (range, share) in cells)
        {
            sum += share * range.GetSlopeOfLogProbability(z);
        }

        return sum;
    }
}
