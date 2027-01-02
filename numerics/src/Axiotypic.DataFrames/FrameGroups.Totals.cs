// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public sealed partial class FrameGroups
{
    // The type of the column selects exactly one of these overloads, as it does for the grouped Sum.
#pragma warning disable RS0026
    /// <summary>Totals each group's integers up to and including each row.</summary>
    /// <returns>A new series in input order with the suffix <c>_running_total</c>.</returns>
    /// <remarks>
    /// Sort by date before grouping to total visits in time order. With <see cref="MissingValueHandling.Propagate"/>, a missing
    /// value makes the total missing on its row and on every later row of the group. With <see cref="MissingValueHandling.Omit"/>,
    /// only its own row is missing, and the total resumes at the next present value.
    /// <para>
    /// The arithmetic is that of <see cref="FrameColumnExtensions.Sum{T}(ColumnRef{T}, MissingValueHandling)"/>. Each row holds a
    /// total, so an overflow throws even if a later missing value would make the grouped sum missing, as it does by
    /// default. Missing values match within a key column. Rows share a total only when all grouping columns match.
    /// The result has its own storage and no categories or value labels.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The column does not match or is not numeric.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The missing value rule is unknown.</exception>
    /// <exception cref="InvalidOperationException">The column is categorical.</exception>
    /// <exception cref="OverflowException">A value or total is outside the range of a signed 64-bit integer, or equals
    /// <see cref="long.MaxValue"/>, which represents NA.</exception>
    public ReadOnlySeries<NaInt<long>> RunningTotal<T>(ColumnRef<T> column, MissingValueHandling missing = MissingValueHandling.Propagate)
        where T : struct, IBinaryInteger<T> =>
        AccumulateRows<T, NaInt<long>, NumberTotal<T, NaInt<long>>>(column, missing);

    /// <summary>Totals each group's numbers up to and including each row.</summary>
    /// <remarks>
    /// Sort by date before grouping to total visits in time order. With <see cref="MissingValueHandling.Propagate"/>, a missing
    /// value makes the total missing on its row and on every later row of the group. With <see cref="MissingValueHandling.Omit"/>,
    /// only its own row is missing, and the total resumes at the next present value.
    /// <para>
    /// The totals are doubles, added in input order as in
    /// <see cref="FrameColumnExtensions.Sum{T}(ColumnRef{T}, MissingValueHandling)"/>. A total that overflows becomes infinite and
    /// does not throw. Opposite infinities make it NaN, which stays on every later row that has a value. Missing
    /// values match within a key column. Rows share a total only when all grouping columns match. The result has its own
    /// storage and no categories or value labels.
    /// </para>
    /// </remarks>
    /// <returns>A new series in input order with the suffix <c>_running_total</c>.</returns>
    /// <exception cref="ArgumentException">The column does not match.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The missing value rule is unknown.</exception>
    /// <exception cref="InvalidOperationException">The column is categorical.</exception>
    public ReadOnlySeries<double> RunningTotal(ColumnRef<double> column, MissingValueHandling missing = MissingValueHandling.Propagate) =>
        AccumulateRows<double, double, NumberTotal<double, double>>(column, missing);

    /// <inheritdoc cref="RunningTotal(ColumnRef{double}, MissingValueHandling)"/>
    public ReadOnlySeries<double> RunningTotal(ColumnRef<float> column, MissingValueHandling missing = MissingValueHandling.Propagate) =>
        AccumulateRows<float, double, NumberTotal<float, double>>(column, missing);

    /// <inheritdoc cref="RunningTotal(ColumnRef{double}, MissingValueHandling)"/>
    public ReadOnlySeries<double> RunningTotal(ColumnRef<Half> column, MissingValueHandling missing = MissingValueHandling.Propagate) =>
        AccumulateRows<Half, double, NumberTotal<Half, double>>(column, missing);

    /// <inheritdoc cref="RunningTotal(ColumnRef{double}, MissingValueHandling)"/>
    public ReadOnlySeries<double> RunningTotal<T>(ColumnRef<NaFloat<T>> column, MissingValueHandling missing = MissingValueHandling.Propagate)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T> =>
        AccumulateRows<NaFloat<T>, double, NumberTotal<NaFloat<T>, double>>(column, missing);

    /// <summary>Totals each group's decimals up to and including each row.</summary>
    /// <remarks><inheritdoc cref="RunningTotal{T}(ColumnRef{T}, MissingValueHandling)" path="/remarks/node()"/></remarks>
    /// <returns>A new series in input order with the suffix <c>_running_total</c>.</returns>
    /// <exception cref="ArgumentException">The column does not match.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The missing value rule is unknown.</exception>
    /// <exception cref="InvalidOperationException">The column is categorical.</exception>
    /// <exception cref="OverflowException">A total is outside the range of a decimal.</exception>
    public ReadOnlySeries<NaValue<decimal>> RunningTotal(ColumnRef<decimal> column, MissingValueHandling missing = MissingValueHandling.Propagate) =>
        AccumulateRows<decimal, NaValue<decimal>, DecimalTotal>(column, missing);

    /// <inheritdoc cref="RunningTotal(ColumnRef{decimal}, MissingValueHandling)"/>
    public ReadOnlySeries<NaValue<decimal>> RunningTotal(
        ColumnRef<NaValue<decimal>> column, MissingValueHandling missing = MissingValueHandling.Propagate) =>
        AccumulateRows<NaValue<decimal>, NaValue<decimal>, DecimalTotal>(column, missing);
#pragma warning restore RS0026

    private ReadOnlySeries<TResult> AccumulateRows<T, TResult, TTotal>(ColumnRef<T> column, MissingValueHandling missing)
        where T : IEquatable<T>
        where TResult : IEquatable<TResult>
        where TTotal : struct, ITotal<T, TResult>
    {
        ArgumentNullException.ThrowIfNull(column);
        FrameColumnExtensions.RequireNumeric(column, nameof(column));
        FrameColumnExtensions.ValidateMissing(missing);
        var values = FrameColumnExtensions.Measurements(Source, column, nameof(column));
        var absent = Series.Missing<TResult>();
        var result = new TResult[values.Length];
        for (int group = 0; group < Count; group++)
        {
            var total = default(TTotal);
            bool stopped = false;
            foreach (int row in Positions(group))
            {
                var value = values[row];
                bool gap = CategorySet.IsMissing(value);
                stopped |= gap && missing == MissingValueHandling.Propagate;
                result[row] = gap || stopped ? absent : total.Add(value);
            }
        }

        return new(result, column.Name + "_running_total");
    }

    // The default value of each implementation is a total of zero, and Add receives present values only.
    private interface ITotal<in T, out TResult>
    {
        TResult Add(T value);
    }

    private struct NumberTotal<T, TResult> : ITotal<T, TResult>
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        private TResult _total;

        public TResult Add(T value) =>
            _total = checked(_total + NumericsNumberHelper.ConvertInputChecked<T, TResult>(value));
    }

    private struct DecimalTotal : ITotal<decimal, NaValue<decimal>>, ITotal<NaValue<decimal>, NaValue<decimal>>
    {
        private decimal _total;

        public NaValue<decimal> Add(decimal value) => _total += value;

        public NaValue<decimal> Add(NaValue<decimal> value) => _total += value.Value;
    }
}
