// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>Moves each value a number of rows later, so that a row holds an earlier value.</summary>
    /// <inheritdoc cref="Lag{T, TResult}(IReadOnlySeries{T}, int)"/>
    public static Series<T> Lag<T>(this IReadOnlySeries<T> series, int rows)
        where T : struct, INumberBase<T>
    {
        return Lag<T, T>(series, rows);
    }

    /// <summary>
    /// Moves each value a number of rows later, so that a row holds an earlier value, and converts it to
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <typeparam name="T">The type of the values.</typeparam>
    /// <typeparam name="TResult">The type of the result. It needs a missing value, NaN or NA.</typeparam>
    /// <param name="series">The values, in order of time and with one row for each period.</param>
    /// <param name="rows">How many rows earlier to look, at least one.</param>
    /// <returns>A series of the same length and name. The first <paramref name="rows"/> values are missing.</returns>
    /// <remarks>
    /// This counts rows and does not look at dates. <see cref="Resampler"/> leaves out empty periods by default, and a
    /// lag of one row can then skip a month. Set <see cref="ResamplingOptions.EmptyPeriods"/> to give every period a row.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rows"/> is less than one.</exception>
    /// <exception cref="OverflowException">The series is not empty and <typeparamref name="TResult"/> has no NaN or NA,
    /// as for <see cref="decimal"/> and <see cref="int"/>, or a value is outside its range.</exception>
    public static Series<TResult> Lag<T, TResult>(this IReadOnlySeries<T> series, int rows)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        return CompareRows<T, TResult>(
            series, rows, static (_, earlier) => NumericsNumberHelper.ConvertInputChecked<T, TResult>(earlier));
    }

    /// <summary>Subtracts from each value the one a number of rows earlier.</summary>
    /// <inheritdoc cref="Difference{T, TResult}(IReadOnlySeries{T}, int)"/>
    public static Series<T> Difference<T>(this IReadOnlySeries<T> series, int rows)
        where T : struct, INumberBase<T>
    {
        return Difference<T, T>(series, rows);
    }

    /// <summary>
    /// Subtracts from each value the one a number of rows earlier, with a result of type <typeparamref name="TResult"/>.
    /// </summary>
    /// <returns>A series of the same length and name. The first <paramref name="rows"/> values are missing, and so is a
    /// change to or from a missing value.</returns>
    /// <exception cref="OverflowException">The series is not empty and <typeparamref name="TResult"/> has no NaN or NA,
    /// as for <see cref="decimal"/> and <see cref="int"/>, or a value or a difference is outside its range.</exception>
    /// <inheritdoc cref="Lag{T, TResult}(IReadOnlySeries{T}, int)"/>
    public static Series<TResult> Difference<T, TResult>(this IReadOnlySeries<T> series, int rows)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        return CompareRows<T, TResult>(series, rows, Subtract<T, TResult>);
    }

    /// <summary>
    /// Gets the percentage change of each value from the one a number of rows earlier, as a fraction. A rise from 10 to
    /// 11 is 0.1.
    /// </summary>
    /// <inheritdoc cref="RelativeChange{T, TResult}(IReadOnlySeries{T}, int)"/>
    public static Series<T> RelativeChange<T>(this IReadOnlySeries<T> series, int rows)
        where T : struct, IFloatingPointIeee754<T>
    {
        return RelativeChange<T, T>(series, rows);
    }

    /// <summary>
    /// Gets the percentage change of each value from the one a number of rows earlier, as a fraction of type
    /// <typeparamref name="TResult"/>. A rise from 10 to 11 is 0.1.
    /// </summary>
    /// <typeparam name="T">The type of the values.</typeparam>
    /// <typeparam name="TResult">The type of the result.</typeparam>
    /// <param name="series">The values, in order of time and with one row for each period.</param>
    /// <param name="rows">How many rows earlier to look, at least one.</param>
    /// <returns>A series of the same length and name. The first <paramref name="rows"/> values are missing, and so is a
    /// change to or from a missing value.</returns>
    /// <remarks>
    /// The change is the difference divided by the earlier value. From zero, it is infinite, or NaN if the later value
    /// is zero too. From a negative value it has the opposite sign to the difference, so a rise from -10 to 5 is -1.5.
    /// <para>
    /// This counts rows and does not look at dates. <see cref="Resampler"/> leaves out empty periods by default, and a
    /// lag of one row can then skip a month. Set <see cref="ResamplingOptions.EmptyPeriods"/> to give every period a row.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rows"/> is less than one.</exception>
    public static Series<TResult> RelativeChange<T, TResult>(this IReadOnlySeries<T> series, int rows)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        return NumericsNumberHelper.IsNarrowerThanDouble<TResult>()
            ? CompareRows<T, TResult>(
                series, rows, static (value, earlier) => TResult.CreateChecked(Divide<double>(value, earlier)))
            : CompareRows<T, TResult>(series, rows, Divide<TResult>);

        static TNumber Divide<TNumber>(T value, T earlier)
            where TNumber : struct, IFloatingPointIeee754<TNumber>
        {
            var from = NumericsNumberHelper.ConvertInputChecked<T, TNumber>(earlier);
            var difference = Subtract<T, TNumber>(value, earlier);

            if (TNumber.IsInfinity(difference))
            {
                // The difference of two large values of opposite sign can overflow, and their ratio does not.
                var to = NumericsNumberHelper.ConvertInputChecked<T, TNumber>(value);

                if (TNumber.IsFinite(to) && TNumber.IsFinite(from))
                {
                    return (to / from) - TNumber.One;
                }
            }

            return difference / from;
        }
    }

    /// <summary>Combines each value with the one a number of rows earlier, and marks the first rows as missing.</summary>
    private static Series<TResult> CompareRows<T, TResult>(IReadOnlySeries<T> series, int rows, Func<T, T, TResult> combine)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rows);

        var values = series.AsReadOnlySpan();
        var result = new TResult[values.Length];

        FillMissing(result.AsSpan(0, Math.Min(rows, result.Length)), "The first row of a lag or change");

        for (var i = rows; i < result.Length; i++)
        {
            result[i] = combine(values[i], values[i - rows]);
        }

        return new Series<TResult>(result, series.Name);
    }

    private static void FillMissing<T>(Span<T> values, string cause)
        where T : struct, INumberBase<T>
    {
        if (!values.IsEmpty)
        {
            values.Fill(NumericsNumberHelper.GetMissing<T>(cause));
        }
    }

    private static TResult Subtract<T, TResult>(T value, T earlier)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        // Subtract close values before converting them, because the conversion can round large integers and decimals.
        if (typeof(T) != typeof(TResult)
            && NumericsNumberHelper.IsComputedInDouble<TResult>()
            && T.IsNegative(value) == T.IsNegative(earlier))
        {
            return TResult.CreateChecked(NumericsNumberHelper.SubtractSameSign(value, earlier));
        }

        return checked(NumericsNumberHelper.ConvertInputChecked<T, TResult>(value)
            - NumericsNumberHelper.ConvertInputChecked<T, TResult>(earlier));
    }
}
