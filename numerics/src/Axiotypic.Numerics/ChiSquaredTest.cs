// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

/// <summary>
/// Pearson's chi-squared tests of counts. They need the counts themselves, and not percentages or means, and each
/// observation must be independent and counted once.
/// </summary>
/// <remarks>A missing count makes the statistic and the p-value NaN.</remarks>
public static class ChiSquaredTest
{
    // SciPy allows the same difference between the totals.
    private const double TotalTolerance = 1.4901161193847656E-08;

    // A double can represent every whole number up to this one.
    private const double WholeNumberLimit = 1L << 53;

    /// <summary>Tests whether every category is equally likely.</summary>
    /// <param name="observed">The number of observations in each of at least two categories. If all are zero, the
    /// statistic is NaN.</param>
    /// <exception cref="NumericsArgumentException">There are fewer than two categories, or a count is
    /// negative.</exception>
    public static ChiSquaredTestResult GoodnessOfFit<T>(ReadOnlySpan<T> observed)
        where T : struct, INumber<T>
    {
        ValidateCategories(observed.Length, 1);

        // Rounding the mean before subtraction can turn a perfect fit into a rejection. Measure the
        // deviations from a common origin and keep the squares in range until the final division.
        var center = new SampleCenter<T, double>(observed);
        var expected = Math.ScaleB(GetCount(center.Origin), -center.Exponent) + center.MeanOffset;
        var squares = 0.0;

        foreach (var item in observed)
        {
            ValidateCount(item);
            var deviation = center.GetDeviation(item);
            squares += deviation * deviation;
        }

        return CreateResult(Math.ScaleB(squares / expected, center.Exponent),
            observed.Length - 1, Math.ScaleB(expected, center.Exponent));
    }

    /// <summary>Tests equal category probabilities for a rank-one tensor of counts.</summary>
    /// <inheritdoc cref="GoodnessOfFit{T}(ReadOnlySpan{T})"/>
    [OverloadResolutionPriority(-1)]
    public static ChiSquaredTestResult GoodnessOfFit<T>(ReadOnlyTensorSpan<T> observed)
        where T : struct, INumber<T>
    {
        using var counts = new TensorSample<T>(observed);
        return GoodnessOfFit(counts.Values);
    }

    /// <inheritdoc cref="GoodnessOfFit{T}(ReadOnlySpan{T})"/>
    public static ChiSquaredTestResult GoodnessOfFit<T>(IReadOnlySeries<T> observed)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(observed);
        return GoodnessOfFit(observed.AsReadOnlySpan());
    }

    /// <summary>Tests whether observations come from a distribution with the expected counts.</summary>
    /// <param name="observed">The number of observations in each of at least two categories.</param>
    /// <param name="expected">The expected number in each category, which need not be whole. If one is zero, the
    /// statistic is infinite, or NaN if the observed count is also zero.</param>
    /// <param name="estimatedParameters">How many parameters of the distribution were estimated from the same
    /// observations. Each takes away a degree of freedom.</param>
    /// <exception cref="NumericsArgumentException">The lengths differ, a count is negative, the totals differ by more
    /// than rounding, or no degrees of freedom are left.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The number of estimated parameters is negative.</exception>
    public static ChiSquaredTestResult GoodnessOfFit<T>(
        ReadOnlySpan<T> observed,
        ReadOnlySpan<double> expected,
        int estimatedParameters = 0)
        where T : struct, INumber<T>
    {
        ArgumentOutOfRangeException.ThrowIfNegative(estimatedParameters);

        if (observed.Length != expected.Length)
        {
            NumericsArgumentException.Throw("Observed and expected counts must be the same length.");
        }

        ValidateCategories(observed.Length, 1 + (long)estimatedParameters);

        var statistic = 0.0;
        var smallest = double.PositiveInfinity;

        for (var i = 0; i < observed.Length; i++)
        {
            var count = GetCount(observed[i]);
            var expectation = GetCount(expected[i]);
            // A large integer can round to its expectation even when the two differ.
            var distance = !NumericsNumberHelper.ConvertsExactlyToDouble<T>() && count >= WholeNumberLimit
                && double.IsFinite(count) && double.IsFinite(expectation) && ExactUnits<T>.IsExact
                ? ExactUnits.Subtract(observed[i], expectation, 1.0)
                : count - expectation;
            statistic += distance / expectation * distance;
            smallest = Math.Min(smallest, expectation);
        }

        // The totals can be too large for a double, and the means cannot.
        var meanObserved = SpanPrimitives.Mean<T, double>(observed);
        var meanExpected = SpanPrimitives.Mean<double>(expected);

        if (Math.Abs(meanObserved - meanExpected) > TotalTolerance * Math.Min(meanObserved, meanExpected))
        {
            NumericsArgumentException.Throw("Observed and expected counts must have the same total.");
        }

        return CreateResult(statistic, observed.Length - 1 - estimatedParameters, smallest);
    }

    /// <summary>Compares observed and expected counts in two rank-one tensors.</summary>
    /// <inheritdoc cref="GoodnessOfFit{T}(ReadOnlySpan{T}, ReadOnlySpan{double}, int)"/>
    [OverloadResolutionPriority(-1)]
    public static ChiSquaredTestResult GoodnessOfFit<T>(
        ReadOnlyTensorSpan<T> observed,
        ReadOnlyTensorSpan<double> expected,
        int estimatedParameters = 0)
        where T : struct, INumber<T>
    {
        using var counts = new TensorSample<T>(observed);
        using var expectations = new TensorSample<double>(expected);
        return GoodnessOfFit(counts.Values, expectations.Values, estimatedParameters);
    }

    /// <inheritdoc cref="GoodnessOfFit{T}(ReadOnlySpan{T}, ReadOnlySpan{double}, int)"/>
    public static ChiSquaredTestResult GoodnessOfFit<T>(
        IReadOnlySeries<T> observed,
        IReadOnlySeries<double> expected,
        int estimatedParameters = 0)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(observed);
        ArgumentNullException.ThrowIfNull(expected);
        return GoodnessOfFit(observed.AsReadOnlySpan(), expected.AsReadOnlySpan(), estimatedParameters);
    }

    /// <summary>
    /// Tests whether the row and the column of an observation are independent, from a table of counts.
    /// </summary>
    /// <remarks>
    /// With a total of at least 2⁵³ or a positive count below 1e-145, the test uses extra storage proportional
    /// to the number of cells. It keeps the margins and the differences from the expected counts in whole units.
    /// </remarks>
    /// <param name="observed">The number of observations in each cell, with at least two rows and two columns. If a
    /// row or column is all zeros, the statistic is NaN, so leave it out.</param>
    /// <param name="continuityCorrection">Whether to apply Yates's correction to a table of two rows and two columns,
    /// which brings each count up to a half closer to the expected one. Larger tables are never corrected.</param>
    /// <exception cref="NumericsArgumentException">The table has fewer than two rows or columns, or a count is
    /// negative.</exception>
    public static ChiSquaredTestResult Independence<T>(
        ReadOnlyNumericMatrix<T> observed,
        bool continuityCorrection = true)
        where T : struct, INumber<T>
    {
        return Independence(new CountTable<T>(observed), continuityCorrection);
    }

    /// <summary>Tests independence in a rank-two tensor of counts, with one observation count per cell.</summary>
    /// <inheritdoc cref="Independence{T}(ReadOnlyNumericMatrix{T}, bool)"/>
    [OverloadResolutionPriority(-1)]
    public static ChiSquaredTestResult Independence<T>(
        ReadOnlyTensorSpan<T> observed, bool continuityCorrection = true)
        where T : struct, INumber<T>
    {
        return Independence(new CountTable<T>(observed), continuityCorrection);
    }

    /// <inheritdoc cref="Independence{T}(ReadOnlyTensorSpan{T}, bool)"/>
    [OverloadResolutionPriority(-1)]
    public static ChiSquaredTestResult Independence<T>(TensorSpan<T> observed, bool continuityCorrection = true)
        where T : struct, INumber<T>
    {
        return Independence(observed.AsReadOnlyTensorSpan(), continuityCorrection);
    }

    private static ChiSquaredTestResult Independence<T>(CountTable<T> observed, bool continuityCorrection)
        where T : struct, INumber<T>
    {
        if (observed.RowCount < 2 || observed.ColumnCount < 2)
        {
            NumericsArgumentException.Throw("A test of independence needs at least two rows and two columns.");
        }

        var degrees = checked((observed.RowCount - 1) * (observed.ColumnCount - 1));
        var rows = new double[observed.RowCount];
        var columns = new double[observed.ColumnCount];
        var isCorrected = continuityCorrection && rows.Length == 2 && columns.Length == 2;
        var total = 0.0;

        for (var row = 0; row < rows.Length; row++)
        {
            for (var column = 0; column < columns.Length; column++)
            {
                var item = observed[row, column];
                var count = GetCount(item);
                rows[row] += count;
                columns[column] += count;
                total += count;

                // Smaller whole totals are exact. At the other end of the range, even the smallest positive
                // expected count stays normal when it is at least (1e-145)² / 2⁵³.
                if (total >= WholeNumberLimit || (count < 1e-145 && !T.IsZero(item)))
                {
                    return ExactIndependence(ContingencyTableStatistics.ExactCounts.Read(observed), degrees, isCorrected);
                }
            }
        }

        var statistic = 0.0;
        var smallest = double.PositiveInfinity;

        for (var row = 0; row < rows.Length; row++)
        {
            for (var column = 0; column < columns.Length; column++)
            {
                // The expected count is the product over the total. The distance from it, times the total, is the
                // difference of two products. Adding what the first lost keeps its digits when they nearly cancel.
                var product = rows[row] * columns[column];
                var lost = Math.FusedMultiplyAdd(rows[row], columns[column], -product);
                var distance = Math.Abs(
                    Math.FusedMultiplyAdd(GetCount(observed[row, column]), total, -product) - lost) / total;

                if (isCorrected)
                {
                    distance -= Math.Min(distance, 0.5);
                }

                var expected = product / total;
                statistic += distance / expected * distance;
                smallest = Math.Min(smallest, expected);
            }
        }

        return CreateResult(statistic, degrees, smallest);
    }

    /// <inheritdoc cref="Independence{T}(ReadOnlyNumericMatrix{T}, bool)"/>
    public static ChiSquaredTestResult Independence<T>(NumericMatrix<T> observed, bool continuityCorrection = true)
        where T : struct, INumber<T>
    {
        return Independence((ReadOnlyNumericMatrix<T>)observed, continuityCorrection);
    }

    private static ChiSquaredTestResult CreateResult(double statistic, int degreesOfFreedom, double smallest)
    {
        return new ChiSquaredTestResult
        {
            Statistic = statistic,
            DegreesOfFreedom = degreesOfFreedom,
            PValue = new ChiSquaredDistribution(degreesOfFreedom).UpperProbability(statistic),
            SmallestExpectedCount = smallest,
        };
    }

    private static void ValidateCategories(int categories, long used)
    {
        if (categories <= used)
        {
            NumericsArgumentException.Throw(
                $"A test with {categories} categories has no degrees of freedom left. It needs at least {used + 1}.");
        }
    }

    private static ChiSquaredTestResult ExactIndependence(
        ContingencyTableStatistics.ExactCounts? table, int degrees, bool isCorrected)
    {
        if (table is null || table.Total.IsZero)
        {
            return CreateResult(double.NaN, degrees, double.NaN);
        }

        var smallest = table.Rows.Min() * table.Columns.Min();
        if (smallest.IsZero)
        {
            return CreateResult(double.NaN, degrees, 0.0);
        }

        // In units of 1 / scale the expected count is the product of the two margins.
        var scale = table.Total * table.PerOne;
        var statistic = 0.0;
        for (var row = 0; row < table.Rows.Length; row++)
        {
            for (var column = 0; column < table.Columns.Length; column++)
            {
                var product = table.Rows[row] * table.Columns[column];
                var distance = BigInteger.Abs((table[row, column] * table.Total) - product);
                var divisor = scale * product;
                if (isCorrected)
                {
                    // Twice the corrected distance remains integral even for an odd total.
                    distance = BigInteger.Max(BigInteger.Zero, (2 * distance) - scale);
                    divisor *= 4;
                }

                statistic += ExactUnits.Divide(distance * distance, divisor);
            }
        }

        return CreateResult(statistic, degrees, ExactUnits.Divide(smallest, scale));
    }

    private static double GetCount<T>(T item)
        where T : struct, INumber<T>
    {
        ValidateCount(item);
        return NumericsNumberHelper.ConvertInputChecked<T, double>(item);
    }

    private static void ValidateCount<T>(T item)
        where T : struct, INumber<T>
    {
        if (item < T.Zero)
        {
            NumericsArgumentException.Throw("A count cannot be negative.");
        }
    }
}
