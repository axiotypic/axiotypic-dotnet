// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>
    /// Writes the sample variance of each value and the ones just before it, as type <typeparamref name="TResult"/>.
    /// </summary>
    /// <typeparam name="T">The type of the values.</typeparam>
    /// <typeparam name="TResult">The type of the results, which is that of <paramref name="destination"/>.</typeparam>
    /// <param name="values">The values, in order of time and with one for each period.</param>
    /// <param name="window">How many values each result covers, including the one at its position. At least
    /// two.</param>
    /// <param name="destination">
    /// Receives a result for each value. The first <paramref name="window"/> - 1 are NaN, because their windows are
    /// not complete. It may be the values themselves, but may not overlap them in another way. Elements after the last
    /// result stay unchanged.
    /// </param>
    /// <remarks>
    /// The result at position i covers positions i - window + 1 to i, so no result uses a later value. A window with a
    /// missing or infinite value gives NaN. If the window is longer than the values, every result is NaN.
    /// <para>
    /// Each window is computed afresh and equals <see cref="Variance{T, TResult}(ReadOnlySpan{T}, T?)"/> of its values.
    /// Large values that leave the window therefore leave no rounding error behind. The time is proportional to the
    /// number of values times the window.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="window"/> is less than two.</exception>
    /// <exception cref="NumericsArgumentException"><paramref name="destination"/> is shorter than the values, or
    /// overlaps them without being the same memory.</exception>
    // Inlining this into a caller, or the checks into this, could bring the compiler to its limit. The additions for
    // each window would then be a call.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RollingVariance<T, TResult>(ReadOnlySpan<T> values, int window, Span<TResult> destination)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(window, 2);
        ValidateRollingDestination(values, destination);

        // Results in place must not replace a value that a later step still needs, so start with the last one.
        for (var end = values.Length; end >= window; end--)
        {
            destination[end - 1] = Variance<T, TResult>(values[(end - window)..end]);
        }

        destination[..Math.Min(window - 1, values.Length)].Fill(TResult.NaN);
    }

    /// <summary>
    /// Writes the Pearson correlation of each pair of values and the ones just before it, as type
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <typeparam name="TX">The type of the first values.</typeparam>
    /// <typeparam name="TY">The type of the second values.</typeparam>
    /// <typeparam name="TResult">The type of the results, which is that of <paramref name="destination"/>.</typeparam>
    /// <param name="x">The first values, in order of time and with one for each period.</param>
    /// <param name="y">The second values, for the same periods.</param>
    /// <param name="window">How many pairs each result covers, including the one at its position. At least
    /// two.</param>
    /// <param name="destination">
    /// Receives a result for each pair. The first <paramref name="window"/> - 1 are NaN, because their windows are not
    /// complete. It may be <paramref name="x"/> or <paramref name="y"/> itself, but may not overlap them in another
    /// way. Elements after the last result stay unchanged.
    /// </param>
    /// <remarks>
    /// The result at position i covers positions i - window + 1 to i, so no result uses a later value. A window gives
    /// NaN if it has a missing or infinite value, or if either side has the same value throughout. If the window is
    /// longer than the values, every result is NaN.
    /// <para>
    /// Each window is computed afresh and equals
    /// <see cref="PearsonCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/> of its pairs. The time is
    /// proportional to the number of pairs times the window.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="window"/> is less than two.</exception>
    /// <exception cref="NumericsArgumentException"><paramref name="x"/> and <paramref name="y"/> differ in length, or
    /// <paramref name="destination"/> is shorter than they are or overlaps one of them without being the same
    /// memory.</exception>
    public static void RollingCorrelation<TX, TY, TResult>(
        ReadOnlySpan<TX> x, ReadOnlySpan<TY> y, int window, Span<TResult> destination)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        NumericsArgumentException.ThrowIfNot(x.Length == y.Length);
        ArgumentOutOfRangeException.ThrowIfLessThan(window, 2);
        ValidateRollingDestination(x, destination);
        ValidateRollingDestination(y, destination);

        for (var end = x.Length; end >= window; end--)
        {
            var pairs = (end - window)..end;
            destination[end - 1] = PearsonCorrelation<TX, TY, TResult>(x[pairs], y[pairs]);
        }

        destination[..Math.Min(window - 1, x.Length)].Fill(TResult.NaN);
    }

    // Not inlined, for the reason that RollingVariance gives.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ValidateRollingDestination<T, TResult>(ReadOnlySpan<T> values, Span<TResult> destination)
        where T : struct
        where TResult : struct
    {
        if (destination.Length < values.Length || OverlapsElsewhere(values, destination[..values.Length]))
        {
            throw new NumericsArgumentException("Supply space for every result, separately or in place.",
                nameof(destination));
        }
    }

    // Returns whether two spans of the same length share memory without having the same type and first element.
    private static bool OverlapsElsewhere<T, TResult>(ReadOnlySpan<T> values, ReadOnlySpan<TResult> destination)
        where T : struct
        where TResult : struct
    {
        return typeof(T) == typeof(TResult)
            ? SpanViews.As<T, TResult>(values).Overlaps(destination, out var offset) && offset != 0
            : !values.IsEmpty
                && !MatrixOutput.Before(in values[^1], in destination[0])
                && !MatrixOutput.Before(in destination[^1], in values[0]);
    }
}
