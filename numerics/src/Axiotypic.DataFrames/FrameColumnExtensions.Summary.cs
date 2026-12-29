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
        column.Mean(Missing.Propagate);

    /// <summary>Computes a checked decimal mean that propagates missing values.</summary>
    public static GroupSummary Mean(this ColumnRef<NaValue<decimal>> column) => column.Mean(Missing.Propagate);

    /// <summary>Computes the grouped arithmetic mean. Decimal inputs return NA-aware decimals. Other numbers return doubles.</summary>
    /// <remarks>Missing values propagate unless explicitly omitted. A group with no present values returns NA or NaN.
    /// Category codes are rejected. Decimal overflow throws.</remarks>
    /// <exception cref="ArgumentException">The column is not numeric.</exception>
    public static GroupSummary Mean<T>(this ColumnRef<T> column, Missing missing)
        where T : struct, INumberBase<T>
    {
        RequireNumeric(column, nameof(column));
        if (typeof(T) == typeof(decimal))
        {
            return DecimalMean<decimal>((ColumnRef<decimal>)(object)column, missing, static x => x);
        }

        return Reduce(column, missing, static x => x, double.NaN, static values => Reduction.Mean<T, double>(values));
    }

    /// <summary>Computes a checked decimal mean, returning NA for an all-missing group or a propagated missing value.</summary>
    public static GroupSummary Mean(this ColumnRef<NaValue<decimal>> column, Missing missing) =>
        DecimalMean(column, missing, static x => x.Value);

    private static GroupSummary DecimalMean<T>(ColumnRef<T> column, Missing missing, Func<T, decimal> unwrap)
        where T : IEquatable<T> =>
        Reduce(column, missing, unwrap, NaValue<decimal>.Na, static values => Reduction.Mean<decimal, decimal>(values));

    private static GroupSummary Reduce<T, TValue, TResult>(ColumnRef<T> column, Missing missing,
        Func<T, TValue> unwrap, TResult absent, Func<ReadOnlySpan<TValue>, TResult> mean)
        where T : IEquatable<T> where TResult : IEquatable<TResult>
    {
        ArgumentNullException.ThrowIfNull(column);
        if (!Enum.IsDefined(missing))
        {
            throw new ArgumentOutOfRangeException(nameof(missing));
        }

        return new(column.Name + "_mean", (groups, name) =>
        {
            var series = groups.Source.Typed(column);
            if (FrameSeries<T>.Categories(series, "frame") is { IsEmpty: false })
            {
                throw new InvalidOperationException(
                    $"Column '{MessageText.Describe(column.Name)}' is categorical. A mean requires numeric measurements.");
            }

            var values = FrameSeries<T>.Values(series, "frame");
            var result = new TResult[groups.Count];
            // Reuse one buffer so the library's mean sees the same values in the same order as a selected series.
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
                    else if (missing == Missing.Propagate)
                    {
                        count = 0;
                        break;
                    }
                }

                result[i] = count == 0 ? absent : mean(buffer.AsSpan(0, count));
            }

            return new ReadOnlySeries<TResult>(result, name);
        });
    }
}
