// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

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
    /// lag of one row can then skip a month. Set <see cref="ResamplingOptions.EmptyPeriodHandling"/> to give every period a row.
    /// <para>
    /// The result has no categories or value labels. An integer result, such as <see cref="NaInt{T}"/>, drops the
    /// fraction of each value first.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rows"/> is less than one.</exception>
    /// <exception cref="ArgumentException">A series cannot hold the result type.</exception>
    /// <exception cref="OverflowException">The series is not empty and the result type has no NaN or NA, as for
    /// <see cref="decimal"/> and <see cref="int"/>, or a value or result is outside the range of an integer result type.
    /// A floating-point result outside its range is infinite instead.</exception>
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
    /// <remarks>
    /// <inheritdoc cref="Lag{T, TResult}(IReadOnlySeries{T}, int)" path="/remarks/node()"/>
    /// <para>
    /// A <see cref="float"/> or <see cref="Half"/> result is the exact difference, rounded once. The exception is a
    /// number type of the caller's own that holds fractions or does not convert to <see cref="BigInteger"/>. Its
    /// difference can be rounded to <see cref="double"/> first, so the result can be one unit in the last place away.
    /// </para>
    /// </remarks>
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
    /// From an infinite value to a finite one, it is -1.
    /// <para>
    /// The values can be outside the range of a <see cref="double"/>, as those of <see cref="Decimal128"/> and
    /// <see cref="BigInteger"/> can. A number type of the caller's own must always convert to <see cref="double"/>. If it
    /// holds fractions, or does not convert to <see cref="BigInteger"/> as well, its finite values and the differences
    /// between them must also be zero or in the normal range of a <see cref="double"/>. Otherwise the result can be wrong
    /// or NaN.
    /// </para>
    /// <para>
    /// This counts rows and does not look at dates. <see cref="Resampler"/> leaves out empty periods by default, and a
    /// lag of one row can then skip a month. Set <see cref="ResamplingOptions.EmptyPeriodHandling"/> to give every period a row.
    /// </para>
    /// <para>
    /// A <see cref="float"/> or <see cref="Half"/> result is the exact change, rounded once. The exception is the same as
    /// for <see cref="Difference{T, TResult}(IReadOnlySeries{T}, int)"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rows"/> is less than one.</exception>
    /// <exception cref="ArgumentException">A series cannot hold the result type.</exception>
    public static Series<TResult> RelativeChange<T, TResult>(this IReadOnlySeries<T> series, int rows)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        // Adding zero turns the negative zero of an unchanged negative value into zero, and changes nothing else.
        return CompareRows<T, TResult>(
            series, rows, static (value, earlier) => DivideChange<T, TResult>(value, earlier) + TResult.Zero);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static TResult DivideChange<T, TResult>(T value, T earlier)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        var from = NumericsNumberHelper.ConvertInputChecked<T, double>(earlier);
        var difference = Subtract<T, double>(value, earlier);

        // A decimal zero can carry a minus sign that it does not show, as -1m + 1m does.
        if (typeof(T) == typeof(decimal) && from == 0)
        {
            from = 0;
        }

        // A number outside the normal range of a double becomes infinite or zero there, or loses digits.
        if (!NumericsNumberHelper.StaysInTheRangeOfDouble<T>()
            && !(double.IsNormal(from) && double.IsNormal(difference))
            && TryDivideOutsideTheRangeOfDouble(value, earlier, from, difference, out TResult result))
        {
            return result;
        }

        // The difference can be infinite where the ratio is not: when two large values of opposite sign overflow, or
        // when only the earlier value is infinite.
        var change = double.IsInfinity(difference)
            ? (NumericsNumberHelper.ConvertInputChecked<T, double>(value) / from) - 1
            : difference / from;
        return NarrowingChange.Round<T, TResult>(change, value, earlier, isRatio: true);
    }

    /// <summary>
    /// Divides the change by the earlier value if converting them to <see cref="double"/> did harm. Apart from missing
    /// values, only a type of the caller's own that cannot be read exactly is then left to the caller.
    /// </summary>
    private static bool TryDivideOutsideTheRangeOfDouble<T, TResult>(
        T value, T earlier, double from, double difference, out TResult result)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        result = default;

        // Two equal values have no difference, and that of two values inside the range can still overflow.
        if (double.IsNaN(from)
            || double.IsNaN(difference)
            || (double.IsNormal(from)
                && (value == earlier
                    || (double.IsInfinity(difference)
                        && double.IsFinite(NumericsNumberHelper.ConvertInputChecked<T, double>(value))))))
        {
            return false;
        }

        if (!T.IsFinite(value) || !T.IsFinite(earlier) || T.IsZero(earlier))
        {
            // Only the sign of a finite value matters here, so 1 or -1 can stand for it.
            result = DivideChange<double, TResult>(ReplaceFinite(value), ReplaceFinite(earlier));
            return true;
        }

        if (!ExactUnits<T>.IsExact)
        {
            return false;
        }

        result = NarrowingChange.DivideExact<T, TResult>(value, earlier);
        return true;

        static double ReplaceFinite(T number)
        {
            return !T.IsFinite(number) || T.IsZero(number) ? NumericsNumberHelper.ConvertInputChecked<T, double>(number)
                : T.IsNegative(number) ? -1
                : 1;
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

        var missing = MissingForChange<TResult>(values.Length);
        var result = Series.NewArray<TResult>(values.Length);
        result.AsSpan(0, Math.Min(rows, result.Length)).Fill(missing);

        for (var i = rows; i < result.Length; i++)
        {
            result[i] = combine(values[i], values[i - rows]);
        }

        return new Series<TResult>(result, series.Name);
    }

    internal static TResult MissingForChange<TResult>(int length) where TResult : struct, INumberBase<TResult>
    {
        // Check the result type before allocating for it. A type without a missing value still suits an empty series.
        Series.ThrowIfNotSupported<TResult>();
        return length == 0 ? default : NumericsNumberHelper.GetMissing<TResult>("The first row of a lag or change");
    }

    internal static TResult Subtract<T, TResult>(T value, T earlier)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        if (typeof(T) != typeof(TResult) && NumericsNumberHelper.IsComputedInDouble<TResult>())
        {
            // Subtract large integers and decimals before converting them, because the conversion can merge close values.
            // Other types convert exactly, and subtracting them in their own type could round.
            var difference = !NumericsNumberHelper.ConvertsExactlyToDouble<T>()
                && T.IsNegative(value) == T.IsNegative(earlier)
                ? NumericsNumberHelper.SubtractSameSign(value, earlier)
                : NumericsNumberHelper.ConvertInputChecked<T, double>(value)
                    - NumericsNumberHelper.ConvertInputChecked<T, double>(earlier);

            // Equal decimals can differ by a negative zero, which adding zero removes.
            return NarrowingChange.Round<T, TResult>(difference, value, earlier, isRatio: false) + TResult.Zero;
        }

        return checked(NumericsNumberHelper.ConvertInputChecked<T, TResult>(value)
            - NumericsNumberHelper.ConvertInputChecked<T, TResult>(earlier));
    }
}
