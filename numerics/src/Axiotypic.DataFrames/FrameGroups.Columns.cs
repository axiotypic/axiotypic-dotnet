// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public sealed partial class FrameGroups
{
    /// <summary>Gets the value a number of rows earlier in the same group.</summary>
    /// <inheritdoc cref="Lag{T, TResult}"/>
    public ReadOnlySeries<T> Lag<T>(ColumnRef<T> column, int rows) where T : struct, INumberBase<T> =>
        Lag<T, T>(column, rows);

    /// <summary>Gets the value a number of rows earlier in the same group and converts it to the result type.</summary>
    /// <returns>A new series in input order with the suffix <c>_lag</c>. The first <paramref name="rows"/> values
    /// in each group are missing.</returns>
    /// <remarks>Sort by date before grouping to compare visits in time order. Missing values count as rows.
    /// Conversion and rounding follow <see cref="SeriesPrimitives.Lag{T, TResult}"/>. The result has its own storage
    /// and no categories or value labels.</remarks>
    /// <exception cref="ArgumentException">The column does not match or the result type is unsupported.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rows"/> is less than one.</exception>
    /// <exception cref="OverflowException">The input is nonempty and the result type cannot store a missing value,
    /// or a checked conversion or calculation overflows.</exception>
    public ReadOnlySeries<TResult> Lag<T, TResult>(ColumnRef<T> column, int rows)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult> =>
        CompareRows<T, TResult>(column, rows, "_lag",
            static (_, earlier) => NumericsNumberHelper.ConvertInputChecked<T, TResult>(earlier));

    /// <summary>Subtracts the value a number of rows earlier in the same group.</summary>
    /// <inheritdoc cref="Difference{T, TResult}"/>
    public ReadOnlySeries<T> Difference<T>(ColumnRef<T> column, int rows) where T : struct, INumberBase<T> =>
        Difference<T, T>(column, rows);

    /// <summary>Subtracts the value a number of rows earlier in the same group, with a result of type
    /// <typeparamref name="TResult"/>.</summary>
    /// <returns>A new series in input order with the suffix <c>_difference</c>. The first <paramref name="rows"/>
    /// values in each group and changes to or from missing values are missing.</returns>
    /// <remarks>Sort by date before grouping to compare visits in time order. Missing values count as rows.
    /// Conversion and rounding follow <see cref="SeriesPrimitives.Difference{T, TResult}"/>. The result has its own
    /// storage and no categories or value labels.</remarks>
    /// <inheritdoc cref="Lag{T, TResult}"/>
    public ReadOnlySeries<TResult> Difference<T, TResult>(ColumnRef<T> column, int rows)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult> =>
        CompareRows<T, TResult>(column, rows, "_difference", SeriesPrimitives.Subtract<T, TResult>);

    private ReadOnlySeries<TResult> CompareRows<T, TResult>(
        ColumnRef<T> column, int rows, string suffix, Func<T, T, TResult> combine)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rows);
        var values = Source.Values(column, nameof(column));
        var missing = SeriesPrimitives.MissingForChange<TResult>(values.Length);
        var result = Series.NewArray<TResult>(values.Length);
        for (int group = 0; group < Count; group++)
        {
            var positions = Positions(group);
            for (int i = 0; i < positions.Length; i++)
            {
                int row = positions[i];
                result[row] = i < rows ? missing : combine(values[row], values[positions[i - rows]]);
            }
        }

        return new(result, column.Name + suffix);
    }

    /// <summary>Ranks present values within each group from lowest to highest, starting at one.
    /// Ties receive their average rank. Missing values receive NaN and take up no ranks.</summary>
    /// <returns>A new series in input order with the suffix <c>_rank</c>.</returns>
    /// <remarks>Uses the same order as <see cref="DataFrameExtensions.SortRows"/>, including any declared
    /// category order. The result has its own storage and no categories or value labels.</remarks>
    /// <exception cref="ArgumentException">The column does not match or its categories are invalid.</exception>
    public ReadOnlySeries<double> Rank<T>(ColumnRef<T> column) where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(column);
        var codes = FrameKeys.Ranks(Source.Typed(column, nameof(column)));
        var result = new double[Source.RowCount];
        var keys = new int[MaxSize];
        var rows = new int[MaxSize];
        for (int group = 0; group < Count; group++)
        {
            int count = 0;
            foreach (int row in Positions(group))
            {
                if (codes[row] < 0)
                {
                    result[row] = double.NaN;
                    continue;
                }

                keys[count] = codes[row];
                rows[count++] = row;
            }

            // Sort a copy so that a subsequent lag still sees the original order.
            keys.AsSpan(0, count).Sort(rows.AsSpan(0, count));
            int first = 0;
            while (first < count)
            {
                int end = first + 1;
                while (end < count && keys[end] == keys[first])
                {
                    end++;
                }

                // The tied rows occupy one-based ranks first + 1 through end.
                double rank = (first + 1.0 + end) / 2;
                for (int i = first; i < end; i++)
                {
                    result[rows[i]] = rank;
                }

                first = end;
            }
        }

        return new(result, column.Name + "_rank");
    }

    /// <summary>Repeats each group's arithmetic mean on all its rows. Any missing value makes the group mean missing.</summary>
    /// <returns>A new series in input order with the suffix <c>_mean</c>.</returns>
    /// <exception cref="ArgumentException">The column does not match or is not numeric.</exception>
    /// <exception cref="InvalidOperationException">The column is categorical.</exception>
    public ReadOnlySeries<double> Mean<T>(ColumnRef<T> column) where T : struct, IBinaryNumber<T> =>
        Mean(column, MissingValueHandling.Propagate);

    /// <summary>Repeats each group's arithmetic mean on all its rows, including rows with missing values.</summary>
    /// <remarks><see cref="MissingValueHandling.Propagate"/> makes the mean missing if any value is missing.
    /// <see cref="MissingValueHandling.Omit"/> uses present values only. A group with no present values has a missing mean.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The missing value rule is unknown.</exception>
    /// <inheritdoc cref="Mean{T}(ColumnRef{T})"/>
    public ReadOnlySeries<double> Mean<T>(ColumnRef<T> column, MissingValueHandling missing)
        where T : struct, IBinaryNumber<T> =>
        RepeatMean<double>(column, column.Mean(missing));

    /// <inheritdoc cref="Mean{T}(ColumnRef{T})"/>
    public ReadOnlySeries<double> Mean<T>(ColumnRef<NaFloat<T>> column)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T> =>
        Mean(column, MissingValueHandling.Propagate);

    /// <inheritdoc cref="Mean{T}(ColumnRef{T}, MissingValueHandling)"/>
    public ReadOnlySeries<double> Mean<T>(ColumnRef<NaFloat<T>> column, MissingValueHandling missing)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T> =>
        RepeatMean<double>(column, column.Mean(missing));

    /// <inheritdoc cref="Mean{T}(ColumnRef{T})"/>
    /// <exception cref="OverflowException">The decimal mean overflows.</exception>
    public ReadOnlySeries<NaValue<decimal>> Mean(ColumnRef<decimal> column) => Mean(column, MissingValueHandling.Propagate);

    /// <inheritdoc cref="Mean{T}(ColumnRef{T}, MissingValueHandling)"/>
    /// <exception cref="OverflowException">The decimal mean overflows.</exception>
    public ReadOnlySeries<NaValue<decimal>> Mean(ColumnRef<decimal> column, MissingValueHandling missing) =>
        RepeatMean<NaValue<decimal>>(column, column.Mean(missing));

    /// <inheritdoc cref="Mean{T}(ColumnRef{T})"/>
    /// <exception cref="OverflowException">The decimal mean overflows.</exception>
    public ReadOnlySeries<NaValue<decimal>> Mean(ColumnRef<NaValue<decimal>> column) => Mean(column, MissingValueHandling.Propagate);

    /// <inheritdoc cref="Mean{T}(ColumnRef{T}, MissingValueHandling)"/>
    /// <exception cref="OverflowException">The decimal mean overflows.</exception>
    public ReadOnlySeries<NaValue<decimal>> Mean(ColumnRef<NaValue<decimal>> column, MissingValueHandling missing) =>
        RepeatMean<NaValue<decimal>>(column, column.Mean(missing));

    private ReadOnlySeries<T> RepeatMean<T>(ColumnRef column, GroupSummary summary) where T : IEquatable<T>
    {
        // Report a mismatched reference against the caller's column before the summary binds it to the frame.
        Source.Require(column, nameof(column));
        var means = (ReadOnlySeries<T>)summary.Evaluate(this, summary.Name);
        if (Count == Source.RowCount)
        {
            // With one row per group, first occurrence order is already input order.
            return means;
        }

        var result = new T[Source.RowCount];
        for (int group = 0; group < Count; group++)
        {
            var mean = means[group];
            foreach (int row in Positions(group))
            {
                result[row] = mean;
            }
        }

        return new(result, summary.Name);
    }
}
