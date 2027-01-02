// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>
/// Pearson's chi-squared tests of counts. They need the counts themselves, and not percentages or means, and each
/// observation must be independent and counted once.
/// </summary>
/// <remarks>
/// <para>Use <c>GoodnessOfFit</c> to compare one set of category counts with a proposed distribution. Use
/// <c>Independence</c> for two categorical variables measured on the same observations. With positive expected
/// counts and no continuity correction, each cell contributes <c>(observed − expected)² / expected</c>.
/// The p-value measures how unusual that sum would be for the proposed model and the test's degrees of freedom.
/// A missing count makes the statistic and the p-value NaN.</para>
/// <para>See <see href="https://doi.org/10.1080/14786440009463897">Pearson (1900)</see> for the statistic and
/// <see href="https://doi.org/10.2307/2340521">Fisher (1922)</see> for the degrees of freedom.</para>
/// </remarks>
public static partial class ChiSquaredTest
{
    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // Here the type of the counts separates the overloads.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    // SciPy allows the same difference between the totals.
    private const double TotalTolerance = 1.4901161193847656E-08;

    // A double can represent every whole number up to this one.
    private const double WholeNumberLimit = 1L << 53;

    /// <summary>Tests whether every category is equally likely.</summary>
    /// <remarks>
    /// With k categories, the expected count in each is the total divided by k. The reference distribution has k − 1
    /// degrees of freedom because the counts must add up to the observed total.
    /// </remarks>
    /// <param name="observed">The number of observations in each of at least two categories. If all are zero, the
    /// statistic is NaN.</param>
    /// <exception cref="NumericsArgumentException">There are fewer than two categories, or a count is
    /// negative.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// int[] counts = [15, 10, 5];
    /// var test = ChiSquaredTest.GoodnessOfFit&lt;int&gt;(counts);
    /// double statistic = test.Statistic; // 2.5 + 0 + 2.5 = 5
    /// double p = test.PValue;            // About 0.082 with 2 degrees of freedom
    /// </code>
    /// </example>
    public static ChiSquaredTestResult GoodnessOfFit<T>(ReadOnlySpan<T> observed)
        where T : struct, INumber<T>
    {
        ValidateCategories(observed.Length, 1);

        if (typeof(T) == typeof(int))
        {
            return IntegerGoodnessOfFit(SpanViews.As<T, int>(observed));
        }

        if (typeof(T) == typeof(long) || typeof(T) == typeof(ulong))
        {
            return LongGoodnessOfFit(observed);
        }

        if (typeof(T) == typeof(double))
        {
            var values = SpanViews.As<T, double>(observed);
            var mean = InterleavedSums.Sum(values) / values.Length;
            var (sum, squaresAboutMean) = InterleavedSums.Deviations(values, mean, 1.0);
            // Correct for the rounding of the mean, using the same accuracy check as sample variance.
            squaresAboutMean -= sum * sum / values.Length;
            if (SampleVariance.IsAccurate<double>(squaresAboutMean, mean, values.Length))
            {
                ValidateCount(TensorPrimitives.Min(values));
                mean += sum / values.Length;
                return CreateResult(squaresAboutMean / mean, values.Length - 1, mean);
            }
        }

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

        // The counts can lie outside the range of a double while their squared deviations divided by the mean fit. The
        // expected count above loses an origin that is too small for a double.
        if (!NumericsNumberHelper.StaysInTheRangeOfDouble<T>() && ExactUnits<T>.IsExact
            && (center.IsBelowResult || expected == 0.0 || !double.IsFinite(expected)))
        {
            return ExactGoodnessOfFit(observed);
        }

        return CreateResult(Math.ScaleB(squares / expected, center.Exponent),
            observed.Length - 1, Math.ScaleB(expected, center.Exponent));
    }

    private static ChiSquaredTestResult ExactGoodnessOfFit<T>(ReadOnlySpan<T> observed)
        where T : struct, INumber<T>
    {
        foreach (var count in observed)
        {
            if (!T.IsFinite(count))
            {
                return CreateResult(double.NaN, observed.Length - 1, double.NaN);
            }
        }

        var units = new ExactUnits<T>(observed);
        var total = BigInteger.Zero;
        var squares = BigInteger.Zero;
        foreach (var item in observed)
        {
            var count = units.Count(item);
            total += count;
            squares += count * count;
        }

        // The integer formula gives a statistic in the same units as the counts.
        var statistic = total.IsZero ? double.NaN
            : ExactUnits.Divide((observed.Length * squares) - (total * total), total * units.PerOne);
        return CreateResult(statistic, observed.Length - 1, ExactUnits.Divide(total, observed.Length * units.PerOne));
    }

    private static ChiSquaredTestResult IntegerGoodnessOfFit(ReadOnlySpan<int> observed)
    {
        // n and each count have at most 31 bits. Both terms of n Σx² − (Σx)² fit in 124 bits,
        // so we can subtract exactly and read the counts just once.
        long total = 0;
        Int128 squares = 0;
        foreach (var count in observed)
        {
            ValidateCount(count);
            total += count;
            squares += (long)count * count;
        }

        var numerator = observed.Length * squares - (Int128)total * total;
        var statistic = numerator <= (1L << 53) && total <= WholeNumberLimit
            ? (double)numerator / total
            : ExactUnits.Divide((BigInteger)numerator, total);
        var mean = total <= WholeNumberLimit ? (double)total / observed.Length : ExactUnits.Divide(total, observed.Length);
        return CreateResult(statistic, observed.Length - 1, mean);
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
        ValidateCounts(observed.Length, expected.Length, estimatedParameters);

        var statistic = 0.0;
        var smallest = double.PositiveInfinity;
        var isInteger64 = typeof(T) == typeof(long) || typeof(T) == typeof(ulong);
        var observedSum = 0.0;

        for (var i = 0; i < observed.Length; i++)
        {
            var count = GetCount(observed[i]);
            // A positive count in an impossible category contributes positive infinity for either sign of zero.
            var expectation = GetCount(expected[i]) + 0.0;
            if (isInteger64)
            {
                // The sum cannot overflow. Add from left to right as Stats.Mean does.
                observedSum += count;
            }

            // A large integer or a decimal fraction can round to its expectation even when the two differ.
            var distance = !NumericsNumberHelper.ConvertsExactlyToDouble<T>()
                && (count >= WholeNumberLimit || !T.IsInteger(observed[i]))
                && double.IsFinite(count) && double.IsFinite(expectation) && ExactUnits<T>.IsExact
                ? CountDifference(observed[i], expectation)
                : count - expectation;
            var ratio = distance / expectation;
            // A tiny expected count can overflow the ratio even when the contribution fits.
            statistic += double.IsInfinity(ratio) && Math.Abs(distance) < 1 && expectation > 0
                ? distance * distance / expectation
                : ratio * distance;
            smallest = Math.Min(smallest, expectation);
        }

        // Other totals can be too large for a double, and the means cannot.
        var meanObserved = isInteger64 ? observedSum / observed.Length : Stats.Mean<T, double>(observed);
        var meanExpected = Stats.Mean<double>(expected);

        if (Math.Abs(meanObserved - meanExpected) > TotalTolerance * Math.Min(meanObserved, meanExpected))
        {
            NumericsArgumentException.Throw("Observed and expected counts must have the same total.");
        }

        return CreateResult(statistic, observed.Length - 1 - estimatedParameters, smallest);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double CountDifference<T>(T observed, double expected) where T : struct, INumber<T>
    {
        // Two nonnegative 64-bit integers differ by at most ulong.MaxValue. Subtract before converting.
        if (typeof(T) == typeof(long) || typeof(T) == typeof(ulong))
        {
            var count = ulong.CreateChecked(observed);
            if (expected < (double)ulong.MaxValue && double.IsInteger(expected))
            {
                var other = (ulong)expected;
                return count >= other ? count - other : -(double)(other - count);
            }

            // ulong.MaxValue rounds up to 2^64. The count is positive, so the difference still fits.
            if (expected == (double)ulong.MaxValue)
            {
                return -(double)(ulong.MaxValue - count + 1);
            }
        }

        return ExactUnits.Subtract(observed, expected, 1.0);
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
        ValidateCounts(TensorViews.VectorLength(observed), TensorViews.VectorLength(expected), estimatedParameters);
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
    /// <para>Under independence, a cell's expected count is its row total times its column total divided by the overall
    /// total. For r rows and c columns the test has (r − 1)(c − 1) degrees of freedom. The default applies a
    /// continuity correction only to 2 by 2 tables.</para>
    /// <para>If summing the counts could round a margin, the test keeps margins and deviations in whole units.
    /// For <see cref="long"/> and <see cref="ulong"/> it stores only the margins.
    /// Other types may need extra storage proportional to the number of cells.</para>
    /// <para>See <see href="https://doi.org/10.2307/2983604">Yates (1934)</see> for the correction.</para>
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
        var unitsPerCount = 1.0;
        var exactLimit = (double)WholeNumberLimit;

        for (var row = 0; row < rows.Length; row++)
        {
            for (var column = 0; column < columns.Length; column++)
            {
                var item = observed[row, column];
                var count = GetCount(item);
                rows[row] += count;
                columns[column] += count;
                total += count;

                // All margins are exact below 2^53 units. For binary fractions, track the finest
                // unit seen so far. For example, quarter counts are safe up to a total of 2^51.
                if (!T.IsInteger(item))
                {
                    // Even a product of two such small counts can underflow in the fast path.
                    if (!NumericsNumberHelper.ConvertsExactlyToDouble<T>() || count < 1e-145 || !double.IsFinite(count))
                    {
                        exactLimit = 0;
                    }
                    else if (!double.IsInteger(count * unitsPerCount))
                    {
                        var bits = ExactProductSum.Significand(count, out var power);
                        unitsPerCount = Math.ScaleB(1.0, -power - BitOperations.TrailingZeroCount((ulong)bits));
                        exactLimit = WholeNumberLimit / unitsPerCount;
                    }
                }

                if (total >= exactLimit)
                {
                    if (typeof(T) == typeof(long) || typeof(T) == typeof(ulong))
                    {
                        return IntegerIndependence(observed, degrees, isCorrected);
                    }

                    if (!isCorrected && typeof(T) == typeof(double)
                        && TryScaledIndependence(observed, rows, columns, degrees, out var result))
                    {
                        return result;
                    }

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

    private static void ValidateCounts(int observedLength, int expectedLength, int estimatedParameters)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(estimatedParameters);

        if (observedLength != expectedLength)
        {
            NumericsArgumentException.Throw("Observed and expected counts must be the same length.");
        }

        ValidateCategories(observedLength, 1 + (long)estimatedParameters);
    }

    private static void ValidateCategories(int categories, long used)
    {
        if (categories <= used)
        {
            NumericsArgumentException.Throw(
                $"A test with {categories} categories has no degrees of freedom left. It needs at least {used + 1}.");
        }
    }

    // A table can consist of small whole counts in large or small units. Use the same integer formula as
    // ExactIndependence when a double can hold every intermediate integer exactly.
    private static bool TryScaledIndependence<T>(CountTable<T> observed, double[] rows, double[] columns,
        int degrees, out ChiSquaredTestResult result) where T : struct, INumber<T>
    {
        result = default;
        var exponent = int.MaxValue;
        for (var i = 0; i < rows.Length; i++)
        {
            for (var j = 0; j < columns.Length; j++)
            {
                var count = GetCount(observed[i, j]);
                if (!double.IsFinite(count))
                {
                    return false;
                }

                if (count != 0)
                {
                    var bits = ExactProductSum.Significand(count, out var power);
                    exponent = Math.Min(exponent, power + BitOperations.TrailingZeroCount((ulong)bits));
                }
            }
        }

        // The smallest nonzero quotient below is at least 2^-53. Scaling it back must not round it again.
        if (exponent < -969)
        {
            return false;
        }

        var unit = Math.ScaleB(1, exponent);
        var scale = Math.ScaleB(1, -exponent);
        Array.Clear(rows);
        Array.Clear(columns);
        var total = 0.0;
        for (var i = 0; i < rows.Length; i++)
        {
            for (var j = 0; j < columns.Length; j++)
            {
                var count = GetCount(observed[i, j]) * scale;
                rows[i] += count;
                columns[j] += count;
                total += count;
            }
        }

        // Each product in the difference is at most total². Bound the denominator and the squared
        // difference separately so that only the division rounds.
        if (total * total >= WholeNumberLimit || rows.Max() * columns.Max() * total >= WholeNumberLimit)
        {
            return false;
        }

        var smallest = rows.Min() * columns.Min();
        var statistic = 0.0;
        for (var i = 0; i < rows.Length; i++)
        {
            for (var j = 0; j < columns.Length; j++)
            {
                var product = rows[i] * columns[j];
                var difference = GetCount(observed[i, j]) * scale * total - product;
                var square = difference * difference;
                if (square >= WholeNumberLimit)
                {
                    return false;
                }

                statistic += square / (total * product);
            }
        }

        result = CreateResult(statistic * unit, degrees, smallest / total * unit);
        return true;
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
                if (distance.IsZero)
                {
                    continue;
                }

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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ValidateCount<T>(T item)
        where T : struct, INumber<T>
    {
        if (item < T.Zero)
        {
            NumericsArgumentException.Throw("A count cannot be negative.");
        }
    }

#pragma warning restore RS0026
}
