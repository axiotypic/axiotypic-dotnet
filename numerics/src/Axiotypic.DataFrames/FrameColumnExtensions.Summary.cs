// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public static partial class FrameColumnExtensions
{
    /// <summary>Counts present entries as integers. Null, NA and floating-point NaN do not count.</summary>
    public static GroupSummary CountPresent<T>(this ColumnRef<T> column) where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(column);
        return new(column.Name + "_present", (groups, name) =>
        {
            var values = groups.Source.Values(column);
            var result = new int[groups.Count];
            for (int i = 0; i < result.Length; i++)
            {
                foreach (int row in groups.Positions(i))
                {
                    if (!CategorySet.IsMissing(values[row]))
                    {
                        result[i]++;
                    }
                }
            }

            return new ReadOnlySeries<int>(result, name);
        });
    }

    /// <summary>Computes a mean that is missing if any group member is missing.</summary>
    /// <exception cref="ArgumentException">The column is not numeric.</exception>
    public static GroupSummary Mean<T>(this ColumnRef<T> column) where T : struct, INumberBase<T> =>
        column.Mean(MissingValueHandling.Propagate);

    /// <summary>Computes a checked decimal mean that propagates missing values.</summary>
    public static GroupSummary Mean(this ColumnRef<NaValue<decimal>> column) => column.Mean(MissingValueHandling.Propagate);

    /// <summary>Computes the grouped arithmetic mean. Decimal inputs return NA-aware decimals. Other numbers return doubles.</summary>
    /// <remarks>Missing values propagate unless explicitly omitted. A group with no present values returns NA or NaN.
    /// Category codes are rejected. Decimal overflow throws.</remarks>
    /// <exception cref="ArgumentException">The column is not numeric.</exception>
    public static GroupSummary Mean<T>(this ColumnRef<T> column, MissingValueHandling missing)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(column);
        if (typeof(T) == typeof(decimal))
        {
            return NumericSummary(column, "_mean", missing,
                static values => (NaValue<decimal>)Reduction.Mean<T, decimal>(values));
        }

        return NumericSummary(column, "_mean", missing, static values => Reduction.Mean<T, double>(values));
    }

    /// <summary>Computes a checked decimal mean, returning NA for an all-missing group or a propagated missing value.</summary>
    public static GroupSummary Mean(this ColumnRef<NaValue<decimal>> column, MissingValueHandling missing) =>
        NumericSummary(column, "_mean", missing,
            static values => (NaValue<decimal>)Reduction.Mean<decimal, decimal>(values));

    // NaValue<decimal> does not implement INumberBase, so the column type selects exactly one Sum overload.
#pragma warning disable RS0026
    /// <summary>Sums each group in input order. A missing value propagates by default. An all-missing group stays missing.</summary>
    /// <remarks>Integers use checked <c>NaInt&lt;long&gt;</c> arithmetic, decimals use <c>NaValue&lt;decimal&gt;</c>
    /// and floating-point numbers use <see cref="double"/>. Category codes are rejected.</remarks>
    /// <exception cref="ArgumentException">The column is not numeric.</exception>
    /// <exception cref="OverflowException">An input or running total exceeds the integer or decimal range,
    /// or equals the reserved integer NA value, <see cref="long.MaxValue"/>.</exception>
    public static GroupSummary Sum<T>(this ColumnRef<T> column, MissingValueHandling missing = MissingValueHandling.Propagate)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(column);
        if (typeof(T) == typeof(decimal))
        {
            return NumericSummary(column, "_sum", missing,
                static values => (NaValue<decimal>)Reduction.SumChecked<T, decimal>(values));
        }

        return NumericsNumberHelper.IsIntegerType<T>()
            ? NumericSummary(column, "_sum", missing, static values => Reduction.SumChecked<T, NaInt<long>>(values))
            : NumericSummary(column, "_sum", missing, static values => Reduction.SumChecked<T, double>(values));
    }

    /// <summary>Sums decimals in input order. Returns NA for an all-missing group
    /// or a propagated missing value.</summary>
    /// <exception cref="OverflowException">A running total exceeds the decimal range.</exception>
    public static GroupSummary Sum(this ColumnRef<NaValue<decimal>> column, MissingValueHandling missing = MissingValueHandling.Propagate) =>
        NumericSummary(column, "_sum", missing,
            static values => (NaValue<decimal>)Reduction.SumChecked<decimal, decimal>(values));
#pragma warning restore RS0026

    internal static GroupSummary NumericSummary<T, TResult>(ColumnRef<T> column, string suffix, MissingValueHandling missing,
        Func<ReadOnlySpan<T>, TResult> calculate) where T : struct, INumberBase<T> where TResult : IEquatable<TResult>
    {
        RequireNumeric(column, nameof(column));
        return Reduce(column, column.Name + suffix, missing, static value => value, calculate, numeric: true);
    }

    internal static GroupSummary NumericSummary<TResult>(ColumnRef<NaValue<decimal>> column, string suffix, MissingValueHandling missing,
        Func<ReadOnlySpan<decimal>, TResult> calculate) where TResult : IEquatable<TResult>
    {
        ArgumentNullException.ThrowIfNull(column);
        return Reduce(column, column.Name + suffix, missing, static value => value.Value, calculate, numeric: true);
    }

    internal static GroupSummary Reduce<T, TValue, TResult>(ColumnRef<T> column, string outputName, MissingValueHandling missing,
        Func<T, TValue> unwrap, Func<ReadOnlySpan<TValue>, TResult> calculate, bool numeric)
        where T : IEquatable<T> where TResult : IEquatable<TResult>
    {
        ValidateMissing(missing);
        return new(outputName, (groups, name) =>
        {
            var values = numeric
                ? Measurements(groups.Source, column, "frame")
                : groups.Source.Values(column);
            var result = new TResult[groups.Count];
            var absent = Series.Missing<TResult>();
            // Reuse one buffer and preserve input order, including for sums that depend on rounding.
            var buffer = new TValue[groups.MaxSize];
            for (int i = 0; i < result.Length; i++)
            {
                int count = 0;
                foreach (int row in groups.Positions(i))
                {
                    var value = values[row];
                    if (!CategorySet.IsMissing(value))
                    {
                        buffer[count++] = unwrap(value);
                    }
                    else if (missing == MissingValueHandling.Propagate)
                    {
                        count = 0;
                        break;
                    }
                }

                if (count == 0 && !CategorySet.IsMissing(absent))
                {
                    throw new InvalidOperationException(
                        $"Summary '{MessageText.Describe(name)}' needs a type that can store a missing result.");
                }

                result[i] = count == 0 ? absent : calculate(buffer.AsSpan(0, count));
            }

            return new ReadOnlySeries<TResult>(result, name);
        });
    }

    /// <summary>Gets the values of a column to calculate with. The numbers of a categorical column are codes.</summary>
    internal static ReadOnlySpan<T> Measurements<T>(FrameColumnIndex source, ColumnRef<T> column, string parameterName)
        where T : IEquatable<T>
    {
        var series = source.Typed(column, parameterName);
        return FrameSeries<T>.Categories(series, parameterName) is { IsEmpty: false }
            ? throw new InvalidOperationException(
                $"Column '{MessageText.Describe(column.Name)}' is categorical. This calculation requires numeric measurements.")
            : FrameSeries<T>.Values(series, parameterName);
    }

    internal static void ValidateMissing(MissingValueHandling missing)
    {
        if (!Enum.IsDefined(missing))
        {
            throw new ArgumentOutOfRangeException(nameof(missing));
        }
    }
}
