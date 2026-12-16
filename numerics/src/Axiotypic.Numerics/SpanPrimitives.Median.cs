// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>
    /// Gets the median (middle value) of a non-empty sequence.
    /// </summary>
    /// <remarks>
    /// Sorts a copy in a buffer rented from <see cref="ArrayPool{T}.Shared"/>. Use the
    /// <see cref="Median{T, TResult, TComparer}(Span{T}, TComparer, MedianMethod)"/> overload to sort
    /// in place and avoid the copy.
    /// </remarks>
    public static T Median<T>(
        ReadOnlySpan<T> span,
        MedianMethod median = MedianMethod.MeanOfMiddleTwo)
        where T : struct, INumber<T>
    {
        return Median<T, T>(span, median);
    }

    /// <summary>
    /// Gets the median (middle value) of a non-empty sequence, accumulating into
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <exception cref="OverflowException">A value is outside the range of <typeparamref name="TResult"/>, or is
    /// missing and <typeparamref name="TResult"/> has no NaN or NA to return.</exception>
    public static TResult Median<T, TResult>(
        ReadOnlySpan<T> span,
        MedianMethod median = MedianMethod.MeanOfMiddleTwo)
        where T : struct, INumber<T>
        where TResult : struct, INumberBase<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(span);
        ValidateMedianMethod(median);

        for (var i = 0; i < span.Length; i++)
        {
            if (T.IsNaN(span[i]))
            {
                return NumericsNumberHelper.ConvertInputChecked<T, TResult>(span[i]);
            }
        }

        var rented = ArrayPool<T>.Shared.Rent(span.Length);

        try
        {
            var buffer = rented.AsSpan(0, span.Length);
            span.CopyTo(buffer);
            buffer.Sort();
            return MedianOfSorted<T, TResult>(buffer, median);
        }
        finally
        {
            // A number type can hold a reference, as BigInteger does, and the pool would keep it alive.
            ArrayPool<T>.Shared.Return(rented, clearArray: RuntimeHelpers.IsReferenceOrContainsReferences<T>());
        }
    }

    /// <summary>
    /// Gets the median (middle value) of a non-empty sequence by sorting <paramref name="span"/>
    /// in place.
    /// </summary>
    /// <exception cref="OverflowException">A value is outside the range of <typeparamref name="TResult"/>, or is
    /// missing and <typeparamref name="TResult"/> has no NaN or NA to return.</exception>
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

        for (var i = 0; i < span.Length; i++)
        {
            if (T.IsNaN(span[i]))
            {
                return NumericsNumberHelper.ConvertInputChecked<T, TResult>(span[i]);
            }
        }

        span.Sort(comparer);
        return MedianOfSorted<T, TResult>(span, median);
    }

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
            _ => MeanOfTwo(TResult.CreateChecked(span[mid - 1]), TResult.CreateChecked(span[mid])),
        };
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

        if (typeof(TResult) == typeof(decimal)
            && Math.Abs((decimal)(object)a) > decimal.MaxValue - Math.Abs((decimal)(object)b))
        {
            // Decimal addition can throw before we can inspect the result. Here both
            // values have the same sign, so their difference fits.
            return a + ((b - a) / two);
        }

        var sum = a + b;
        return TResult.IsFinite(sum) ? sum / two : (a / two) + (b / two);
    }
}
