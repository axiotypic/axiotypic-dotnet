// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public sealed partial class FrameGroups
{
    /// <summary>Counts the present values in each row and the ones just before it in the same group.</summary>
    /// <param name="column">The values to count, of any type. Categorical columns are allowed.</param>
    /// <param name="window">How many rows each count covers, including its own. At least one. At the start of a group,
    /// a count covers the rows available.</param>
    /// <returns>A new series in input order with the suffix <c>_rolling_present</c>. A window with no present values
    /// has a count of zero.</returns>
    /// <remarks>
    /// Sort by date before grouping to count visits in time order. The window counts rows and does not look at dates. A
    /// missing value takes up a row, so a window of three can hold fewer than three present values. Null, NA and
    /// floating-point NaN are missing, as in <see cref="FrameColumnExtensions.CountPresent{T}"/>.
    /// <para>
    /// Missing keys match within a key column. Rows share a window only when all grouping columns match. The result has
    /// its own storage and no categories or value labels. The time does not grow with the window.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The column does not match.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="window"/> is less than one.</exception>
    public ReadOnlySeries<int> RollingCountPresent<T>(ColumnRef<T> column, int window) where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(window);
        var values = Source.Values(column, nameof(column));
        var result = new int[values.Length];
        // Keep a flag for each member, so that a row that leaves the window is not read from the column again.
        var recorded = new bool[MaxSize];
        for (int group = 0; group < Count; group++)
        {
            var positions = Positions(group);
            int present = 0;
            for (int i = 0; i < positions.Length; i++)
            {
                int row = positions[i];
                bool here = !CategorySet.IsMissing(values[row]);
                recorded[i] = here;
                present += here ? 1 : 0;
                if (i >= window)
                {
                    present -= recorded[i - window] ? 1 : 0;
                }

                result[row] = present;
            }
        }

        return new(result, column.Name + "_rolling_present");
    }

    /// <summary>Sums the present integers in each row and the ones just before it in the same group.</summary>
    /// <param name="column">The integers to sum. Categorical columns are rejected.</param>
    /// <param name="window">How many rows each sum covers, including its own. At least one. At the start of a group,
    /// a sum covers the rows available.</param>
    /// <param name="minimumPresent">How many present values a window needs, from one to <paramref name="window"/>. A
    /// window with fewer has a missing sum.</param>
    /// <returns>A new series in input order with the suffix <c>_rolling_sum</c>.</returns>
    /// <remarks>
    /// Sort by date before grouping to sum visits in time order. The window counts rows and does not look at dates. A
    /// missing value takes up a row and is left out of the sum.
    /// <para>
    /// Each sum equals <see cref="FrameColumnExtensions.Sum{T}(ColumnRef{T}, Missing)"/> of the present values in its
    /// window, with the same checks. A window with too few present values is not summed, so it cannot overflow. Each
    /// window is summed afresh, so a value that leaves it has no further effect. The time grows with the number of rows
    /// times the window, up to the size of the group. To total every row so far, use
    /// <see cref="RunningTotal{T}(ColumnRef{T}, Missing)"/>.
    /// </para>
    /// <para>
    /// Missing keys match within a key column. Rows share a window only when all grouping columns match. The result has
    /// its own storage and no categories or value labels.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The column does not match or is not numeric.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="window"/> is less than one, or
    /// <paramref name="minimumPresent"/> is less than one or greater than <paramref name="window"/>.</exception>
    /// <exception cref="InvalidOperationException">The column is categorical.</exception>
    /// <exception cref="OverflowException">A value, or the sum at any step of a window, is outside the range of a signed
    /// 64-bit integer or equals <see cref="long.MaxValue"/>, which represents NA.</exception>
    public ReadOnlySeries<NaInt<long>> RollingSum<T>(ColumnRef<T> column, int window, int minimumPresent)
        where T : struct, IBinaryInteger<T> =>
        CalculateWindows(column, window, minimumPresent, "_rolling_sum", static value => value,
            Reduction.SumChecked<T, NaInt<long>>);

    /// <summary>Sums the present numbers in each row and the ones just before it in the same group.</summary>
    /// <param name="column">The numbers to sum. Categorical columns are rejected.</param>
    /// <param name="window">How many rows each sum covers, including its own. At least one. At the start of a group,
    /// a sum covers the rows available.</param>
    /// <param name="minimumPresent">How many present values a window needs, from one to <paramref name="window"/>. A
    /// window with fewer has a missing sum.</param>
    /// <returns>A new series in input order with the suffix <c>_rolling_sum</c>.</returns>
    /// <remarks>
    /// Sort by date before grouping to sum visits in time order. The window counts rows and does not look at dates. A
    /// missing value takes up a row and is left out of the sum.
    /// <para>
    /// Each sum is a double and equals <see cref="FrameColumnExtensions.Sum{T}(ColumnRef{T}, Missing)"/> of the present
    /// values in its window. A sum that overflows becomes infinite and does not throw. Each window is summed afresh, so a
    /// large or infinite value that leaves it has no further effect. The time grows with the number of rows times the
    /// window, up to the size of the group. To total every row so far, use
    /// <see cref="RunningTotal(ColumnRef{double}, Missing)"/>.
    /// </para>
    /// <para>
    /// Missing keys match within a key column. Rows share a window only when all grouping columns match. The result has
    /// its own storage and no categories or value labels.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The column does not match.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="window"/> is less than one, or
    /// <paramref name="minimumPresent"/> is less than one or greater than <paramref name="window"/>.</exception>
    /// <exception cref="InvalidOperationException">The column is categorical.</exception>
    public ReadOnlySeries<double> RollingSum(ColumnRef<double> column, int window, int minimumPresent) =>
        SumWindows(column, window, minimumPresent);

    /// <inheritdoc cref="RollingSum(ColumnRef{double}, int, int)"/>
    public ReadOnlySeries<double> RollingSum(ColumnRef<float> column, int window, int minimumPresent) =>
        SumWindows(column, window, minimumPresent);

    /// <inheritdoc cref="RollingSum(ColumnRef{double}, int, int)"/>
    public ReadOnlySeries<double> RollingSum(ColumnRef<Half> column, int window, int minimumPresent) =>
        SumWindows(column, window, minimumPresent);

    /// <inheritdoc cref="RollingSum(ColumnRef{double}, int, int)"/>
    public ReadOnlySeries<double> RollingSum<T>(ColumnRef<NaFloat<T>> column, int window, int minimumPresent)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T> =>
        SumWindows(column, window, minimumPresent);

    /// <summary>Sums the present decimals in each row and the ones just before it in the same group.</summary>
    /// <remarks><inheritdoc cref="RollingSum{T}(ColumnRef{T}, int, int)" path="/remarks/node()"/></remarks>
    /// <exception cref="ArgumentException">The column does not match.</exception>
    /// <exception cref="OverflowException">The sum at any step of a window is outside the range of a decimal.</exception>
    /// <inheritdoc cref="RollingSum(ColumnRef{double}, int, int)"/>
    public ReadOnlySeries<NaValue<decimal>> RollingSum(ColumnRef<decimal> column, int window, int minimumPresent) =>
        CalculateWindows(column, window, minimumPresent, "_rolling_sum", static value => value,
            static values => (NaValue<decimal>)Reduction.SumChecked<decimal, decimal>(values));

    /// <inheritdoc cref="RollingSum(ColumnRef{decimal}, int, int)"/>
    public ReadOnlySeries<NaValue<decimal>> RollingSum(
        ColumnRef<NaValue<decimal>> column, int window, int minimumPresent) =>
        CalculateWindows(column, window, minimumPresent, "_rolling_sum", static value => value.Value,
            static values => (NaValue<decimal>)Reduction.SumChecked<decimal, decimal>(values));

    /// <summary>Averages the present numbers in each row and the ones just before it in the same group.</summary>
    /// <param name="column">The numbers to average. Categorical columns are rejected.</param>
    /// <param name="window">How many rows each mean covers, including its own. At least one. At the start of a group,
    /// a mean covers the rows available.</param>
    /// <param name="minimumPresent">How many present values a window needs, from one to <paramref name="window"/>. A
    /// window with fewer has a missing mean.</param>
    /// <returns>A new series in input order with the suffix <c>_rolling_mean</c>.</returns>
    /// <remarks>
    /// Sort by date before grouping to average visits in time order. The window counts rows and does not look at dates.
    /// A missing value takes up a row. The mean divides by the number of present values, not by the window.
    /// <para>
    /// Each mean equals <see cref="FrameColumnExtensions.Mean{T}(ColumnRef{T}, Missing)"/> of the present values in its
    /// window. Each window is averaged afresh, so a large or infinite value that leaves it has no further effect. The
    /// time grows with the number of rows times the window, up to the size of the group.
    /// </para>
    /// <para>
    /// Missing keys match within a key column. Rows share a window only when all grouping columns match. The result has
    /// its own storage and no categories or value labels.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The column does not match or is not numeric.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="window"/> is less than one, or
    /// <paramref name="minimumPresent"/> is less than one or greater than <paramref name="window"/>.</exception>
    /// <exception cref="InvalidOperationException">The column is categorical.</exception>
    public ReadOnlySeries<double> RollingMean<T>(ColumnRef<T> column, int window, int minimumPresent)
        where T : struct, IBinaryNumber<T> =>
        AverageWindows(column, window, minimumPresent);

    /// <inheritdoc cref="RollingMean{T}(ColumnRef{T}, int, int)"/>
    public ReadOnlySeries<double> RollingMean<T>(ColumnRef<NaFloat<T>> column, int window, int minimumPresent)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T> =>
        AverageWindows(column, window, minimumPresent);

    /// <inheritdoc cref="RollingMean{T}(ColumnRef{T}, int, int)"/>
    /// <exception cref="OverflowException">The sum at any step of a window is outside the range of a decimal, even if the
    /// mean would fit.</exception>
    public ReadOnlySeries<NaValue<decimal>> RollingMean(ColumnRef<decimal> column, int window, int minimumPresent) =>
        CalculateWindows(column, window, minimumPresent, "_rolling_mean", static value => value,
            static values => (NaValue<decimal>)Reduction.Mean<decimal, decimal>(values));

    /// <inheritdoc cref="RollingMean(ColumnRef{decimal}, int, int)"/>
    public ReadOnlySeries<NaValue<decimal>> RollingMean(
        ColumnRef<NaValue<decimal>> column, int window, int minimumPresent) =>
        CalculateWindows(column, window, minimumPresent, "_rolling_mean", static value => value.Value,
            static values => (NaValue<decimal>)Reduction.Mean<decimal, decimal>(values));

    private ReadOnlySeries<double> SumWindows<T>(ColumnRef<T> column, int window, int minimumPresent)
        where T : struct, INumberBase<T> =>
        CalculateWindows(column, window, minimumPresent, "_rolling_sum", static value => value,
            Reduction.SumChecked<T, double>);

    private ReadOnlySeries<double> AverageWindows<T>(ColumnRef<T> column, int window, int minimumPresent)
        where T : struct, INumberBase<T> =>
        CalculateWindows(column, window, minimumPresent, "_rolling_mean", static value => value,
            Reduction.Mean<T, double>);

    private ReadOnlySeries<TResult> CalculateWindows<T, TValue, TResult>(ColumnRef<T> column, int window,
        int minimumPresent, string suffix, Func<T, TValue> unwrap, Func<ReadOnlySpan<TValue>, TResult> calculate)
        where T : IEquatable<T>
        where TResult : IEquatable<TResult>
    {
        ArgumentNullException.ThrowIfNull(column);
        FrameColumnExtensions.RequireNumeric(column, nameof(column));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(window);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(minimumPresent);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minimumPresent, window);
        var values = FrameColumnExtensions.Measurements(Source, column, nameof(column));
        var absent = Series.Missing<TResult>();
        var result = new TResult[values.Length];
        // The present values of a window stay together in input order, so each window is a slice. Twice the window leaves
        // room to move the current values to the front only after as many others have left.
        int capacity = (int)Math.Min(MaxSize, 2L * window);
        var present = new TValue[capacity];
        var members = new int[capacity];
        for (int group = 0; group < Count; group++)
        {
            var positions = Positions(group);
            int start = 0;
            int end = 0;
            for (int i = 0; i < positions.Length; i++)
            {
                // One row leaves at each step, so at most one value does.
                if (start < end && members[start] == i - window)
                {
                    start++;
                }

                int row = positions[i];
                var value = values[row];
                if (!CategorySet.IsMissing(value))
                {
                    if (end == capacity)
                    {
                        present.AsSpan(start, end - start).CopyTo(present);
                        members.AsSpan(start, end - start).CopyTo(members);
                        end -= start;
                        start = 0;
                    }

                    present[end] = unwrap(value);
                    members[end++] = i;
                }

                result[row] = end - start < minimumPresent ? absent : calculate(present.AsSpan(start, end - start));
            }
        }

        return new(result, column.Name + suffix);
    }
}
