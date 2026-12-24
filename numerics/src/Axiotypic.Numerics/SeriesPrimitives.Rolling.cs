// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>Gets the sample variance of each value and the ones just before it.</summary>
    /// <inheritdoc cref="RollingVariance{T, TResult}(IReadOnlySeries{T}, int)"/>
    public static Series<T> RollingVariance<T>(this IReadOnlySeries<T> series, int window)
        where T : struct, IFloatingPointIeee754<T>
    {
        return RollingVariance<T, T>(series, window);
    }

    /// <summary>
    /// Gets the sample variance of each value and the ones just before it, with a result of type
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <typeparam name="T">The type of the values.</typeparam>
    /// <typeparam name="TResult">The type of the result.</typeparam>
    /// <param name="series">The values, in order of time and with one row for each period.</param>
    /// <param name="window">How many rows each result covers, including its own. At least two.</param>
    /// <returns>A series of the same length and name. The first <paramref name="window"/> - 1 values are NaN, because
    /// their windows are not complete.</returns>
    /// <remarks>
    /// Row i covers rows i - window + 1 to i, so no result uses a later value. A window with a missing or infinite value
    /// gives NaN. If the window is longer than the series, every result is NaN.
    /// <para>
    /// This keeps the length of the series, as pandas does. <see cref="MovingAverage.Simple(ReadOnlySpan{double}, int)"/>
    /// returns only the complete windows, so its first result belongs to row window - 1 here.
    /// </para>
    /// <para>
    /// Each window is computed afresh and equals <see cref="Variance{T, TResult}(IReadOnlySeries{T}, T?)"/> of its rows.
    /// Large values that leave the window therefore leave no rounding error behind. The time is proportional to the
    /// length of the series times the window.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="window"/> is less than two.</exception>
    /// <exception cref="ArgumentException">A series cannot hold the result type.</exception>
    public static Series<TResult> RollingVariance<T, TResult>(this IReadOnlySeries<T> series, int window)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        var result = CreateRolling<TResult>(series.Length, window);
        var values = series.AsReadOnlySpan();

        for (var end = window; end <= values.Length; end++)
        {
            result[end - 1] = SpanPrimitives.Variance<T, TResult>(values[(end - window)..end]);
        }

        return new Series<TResult>(result, series.Name);
    }

    /// <summary>Gets the Pearson correlation of each pair of values and the ones just before it.</summary>
    /// <inheritdoc cref="RollingCorrelation{TX, TY, TResult}(IReadOnlySeries{TX}, IReadOnlySeries{TY}, int)"/>
    public static Series<T> RollingCorrelation<T>(this IReadOnlySeries<T> x, IReadOnlySeries<T> y, int window)
        where T : struct, IFloatingPointIeee754<T>
    {
        return RollingCorrelation<T, T, T>(x, y, window);
    }

    /// <summary>
    /// Gets the Pearson correlation of each pair of values and the ones just before it, with a result of type
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <typeparam name="TX">The type of the first values.</typeparam>
    /// <typeparam name="TY">The type of the second values.</typeparam>
    /// <typeparam name="TResult">The type of the result.</typeparam>
    /// <param name="x">The first values, in order of time and with one row for each period.</param>
    /// <param name="y">The second values, for the same periods.</param>
    /// <param name="window">How many rows each result covers, including its own. At least two.</param>
    /// <returns>A series of the same length, with the name of <paramref name="x"/>. The first
    /// <paramref name="window"/> - 1 values are NaN, because their windows are not complete.</returns>
    /// <remarks>
    /// Row i covers rows i - window + 1 to i, so no result uses a later value. A window gives NaN if it has a missing or
    /// infinite value, or if either side has the same value throughout. If the window is longer than the series, every
    /// result is NaN.
    /// <para>
    /// Each window is computed afresh and equals
    /// <see cref="PearsonCorrelation{TX, TY, TResult}(IReadOnlySeries{TX}, IReadOnlySeries{TY})"/> of its rows. The time is
    /// proportional to the length of the series times the window.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="window"/> is less than two.</exception>
    /// <exception cref="ArgumentException">A series cannot hold the result type.</exception>
    /// <exception cref="NumericsArgumentException">The series differ in length.</exception>
    public static Series<TResult> RollingCorrelation<TX, TY, TResult>(
        this IReadOnlySeries<TX> x, IReadOnlySeries<TY> y, int window)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        NumericsArgumentException.ThrowIfNot(x.Length == y.Length);
        var result = CreateRolling<TResult>(x.Length, window);
        var valuesX = x.AsReadOnlySpan();
        var valuesY = y.AsReadOnlySpan();

        for (var end = window; end <= result.Length; end++)
        {
            var rows = (end - window)..end;
            result[end - 1] = SpanPrimitives.PearsonCorrelation<TX, TY, TResult>(valuesX[rows], valuesY[rows]);
        }

        return new Series<TResult>(result, x.Name);
    }

    /// <summary>Creates the results of a rolling statistic, with NaN for the windows that are not complete.</summary>
    private static T[] CreateRolling<T>(int length, int window)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(window, 2);
        var result = Series.NewArray<T>(length);
        result.AsSpan(0, Math.Min(window - 1, length)).Fill(T.NaN);
        return result;
    }
}
