// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class Stats
{
    /// <summary>
    /// Gets the median (middle value) of a non-empty sequence.
    /// </summary>
    /// <remarks>
    /// Reorders a copy in a buffer rented from <see cref="ArrayPool{T}.Shared"/>, without sorting all of it. Use
    /// the <see cref="Median{T, TResult, TComparer}(Span{T}, TComparer, MedianMethod)"/> overload to sort
    /// in place and avoid the copy.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="median"/> is unknown.</exception>
    public static T Median<T>(
        this ReadOnlySpan<T> span,
        MedianMethod median = MedianMethod.MeanOfMiddleTwo)
        where T : struct, INumber<T>
    {
        return Median<T, T>(span, median);
    }

    /// <summary>
    /// Gets the median (middle value) of a non-empty sequence, with a result of type
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// A <see cref="double"/>, <see cref="float"/>, <see cref="Half"/>, <see cref="BFloat16"/> or <see cref="Decimal32"/>
    /// result, with or without NA, uses a <see cref="double"/> midpoint. For integers and decimals of opposite
    /// signs that can lose digits on conversion, the two middle values are added before conversion.
    /// </remarks>
    /// <exception cref="OverflowException">A middle value is outside the range of <typeparamref name="TResult"/>,
    /// or a value is missing and <typeparamref name="TResult"/> has no NaN or NA to return.</exception>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="median"/> is unknown.</exception>
    public static TResult Median<T, TResult>(
        this ReadOnlySpan<T> span,
        MedianMethod median = MedianMethod.MeanOfMiddleTwo)
        where T : struct, INumber<T>
        where TResult : struct, INumberBase<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(span);
        ValidateMedianMethod(median);

        if (TryGetMissing(span, out var missing))
        {
            return NumericsNumberHelper.ConvertInputChecked<T, TResult>(missing);
        }

        using var buffer = new PooledBuffer<T>(span.Length);
        var values = buffer.Values;
        span.CopyTo(values);
        Selection.Place(values, (values.Length - 1) / 2, values.Length / 2);
        return MedianOfSorted<T, TResult>(values, median);
    }

    /// <summary>
    /// Gets the median (middle value) of a non-empty sequence by sorting <paramref name="span"/>
    /// in place.
    /// </summary>
    /// <inheritdoc cref="Median{T, TResult}(ReadOnlySpan{T}, MedianMethod)"/>
    /// <exception cref="ArgumentNullException"><paramref name="comparer"/> is <see langword="null"/>.</exception>
    public static TResult Median<T, TResult, TComparer>(
        Span<T> span,
        TComparer comparer,
        MedianMethod median = MedianMethod.MeanOfMiddleTwo)
        where T : struct, INumber<T>
        where TResult : struct, INumberBase<TResult>
        where TComparer : IComparer<T>
    {
        EmptySequenceException.ThrowIfEmpty(span);
        ArgumentNullException.ThrowIfNull(comparer);
        ValidateMedianMethod(median);

        if (TryGetMissing(span, out var missing))
        {
            return NumericsNumberHelper.ConvertInputChecked<T, TResult>(missing);
        }

        span.Sort(comparer);
        return MedianOfSorted<T, TResult>(span, median);
    }

    private static bool TryGetMissing<T>(ReadOnlySpan<T> span, out T missing)
        where T : struct, INumber<T>
    {
        foreach (var value in span)
        {
            if (T.IsNaN(value))
            {
                missing = value;
                return true;
            }
        }

        missing = default;
        return false;
    }

    /// <summary>Gets the median of a non-empty sequence whose middle elements are where a sort puts them.</summary>
    private static TResult MedianOfSorted<T, TResult>(ReadOnlySpan<T> span, MedianMethod median)
        where T : struct, INumber<T>
        where TResult : struct, INumberBase<TResult>
    {
        var n = span.Length;
        var mid = n / 2;

        if ((n & 1) == 1)
        {
            return TResult.CreateChecked(span[mid]);
        }

        return median switch
        {
            MedianMethod.SmallerOfMiddleTwo => TResult.CreateChecked(span[mid - 1]),
            MedianMethod.LargerOfMiddleTwo => TResult.CreateChecked(span[mid]),

            // A value can be outside a narrow type that the mean fits, and rounding it first would round twice.
            _ when NumericsNumberHelper.IsStatisticComputedInDouble<TResult>() => TResult.CreateChecked(
                MidpointAsDouble(span[mid - 1], span[mid])),
            _ => MeanOfTwo(TResult.CreateChecked(span[mid - 1]), TResult.CreateChecked(span[mid])),
        };
    }

    // Only signed types whose values can round on conversion to double need the original pair.
    private static bool NeedsOriginalMidpoint<T>() =>
        typeof(T) == typeof(long) || typeof(T) == typeof(NaInt<long>)
        || typeof(T) == typeof(Int128) || typeof(T) == typeof(NaInt<Int128>)
        || (IntPtr.Size == 8 && (typeof(T) == typeof(nint) || typeof(T) == typeof(NaInt<nint>)))
        || typeof(T) == typeof(BigInteger) || typeof(T) == typeof(decimal)
        || NumericsNumberHelper.IsDecimalFloatingPoint<T>();

    private static double MidpointAsDouble<T>(T a, T b)
        where T : struct, INumberBase<T>
    {
        if (NeedsOriginalMidpoint<T>() && T.IsNegative(a) != T.IsNegative(b) && T.IsFinite(a) && T.IsFinite(b))
        {
            // A sum of opposite signs stays between its terms, even for integers with a reserved NA value.
            if (NumericsNumberHelper.IsDecimalFloatingPoint<T>())
            {
                return NumericsNumberHelper.SubtractInDecimal128(a, -b, 0.5);
            }

            // A BigInteger sum can exceed the range of a double before division.
            return typeof(T) == typeof(BigInteger)
                ? ExactUnits.Divide(BigInteger.CreateChecked(a + b), 2)
                : double.CreateChecked(a + b) * 0.5;
        }

        return MeanOfTwo(double.CreateChecked(a), double.CreateChecked(b));
    }

    private static void ValidateMedianMethod(MedianMethod median)
    {
        if (median is not (MedianMethod.SmallerOfMiddleTwo
            or MedianMethod.LargerOfMiddleTwo
            or MedianMethod.MeanOfMiddleTwo))
        {
            throw new ArgumentOutOfRangeException(nameof(median), median, "Invalid median method.");
        }
    }

    private static TResult MeanOfTwo<TResult>(TResult a, TResult b)
        where TResult : struct, INumberBase<TResult>
    {
        var two = TResult.One + TResult.One;

        if (TResult.IsNegative(a) != TResult.IsNegative(b))
        {
            return (a + b) / two;
        }

        if (TResult.One / two == TResult.Zero)
        {
            var qa = a / two;
            var qb = b / two;
            var ra = a - (qa * two);
            var rb = b - (qb * two);
            return qa + qb + ((ra + rb) / two);
        }

        // In base ten, a sum that gains a digit can round, and half of it can then lie outside the two values. A sum of
        // decimals can also throw. The difference between values of the same sign always fits, and adding half of it
        // stays between them.
        if ((typeof(TResult) == typeof(decimal) || NumericsNumberHelper.IsDecimalFloatingPoint<TResult>())
            && TResult.IsFinite(a)
            && TResult.IsFinite(b))
        {
            return a + ((b - a) / two);
        }

        var sum = a + b;
        return TResult.IsFinite(sum) ? sum / two : (a / two) + (b / two);
    }
}
