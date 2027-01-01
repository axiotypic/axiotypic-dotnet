// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Stats
{
    /// <summary>
    /// Gets the median (middle value) of a non-empty sequence.
    /// </summary>
    /// <remarks>
    /// With an even count, the default is the mean of the two middle values. Use <c>Median&lt;int, double&gt;</c> to
    /// keep the fraction for integer data. A missing value makes the median missing.
    /// Reorders a copy in a buffer rented from <see cref="ArrayPool{T}.Shared"/>, without sorting all of it. Use
    /// <see cref="MedianInPlace{T, TResult, TComparer}(Span{T}, TComparer, MedianMethod)"/> to sort in place and
    /// avoid the copy.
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
    /// The default for an even count is the mean of the two middle values. Choose
    /// <see cref="MedianMethod.SmallerOfMiddleTwo"/> or <see cref="MedianMethod.LargerOfMiddleTwo"/> to select one of
    /// them instead. A missing value makes the median missing if the result type supports it.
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
    /// Sorts <paramref name="span"/> in place with <paramref name="comparer"/> and returns the median in that order.
    /// If a value is missing, the values keep their order, and the median is missing if the result type supports it.
    /// </summary>
    /// <remarks>
    /// The comparer also decides which middle value is the smaller. With a descending comparer,
    /// <see cref="MedianMethod.SmallerOfMiddleTwo"/> gives the larger number.
    /// To leave the values as they are, call <see cref="Median{T, TResult}(ReadOnlySpan{T}, MedianMethod)"/>. If this
    /// comparer reverses the two middle values, the last digit of their mean can differ between the two calls for a
    /// <see cref="decimal"/>, <see cref="Decimal64"/> or <see cref="Decimal128"/> result.
    /// If a middle value does not fit <typeparamref name="TResult"/>, the call throws after it has sorted the values.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="comparer"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The comparer throws an exception. <paramref name="span"/> may then no
    /// longer hold all its original values.</exception>
    /// <exception cref="ArgumentException">The sort finds that the comparer is inconsistent, or the comparer throws an
    /// <see cref="IndexOutOfRangeException"/>, which the sort reads the same way. <paramref name="span"/> may then no
    /// longer hold all its original values.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// int[] values = [3, 1, 2];
    /// int median = Stats.MedianInPlace&lt;int, int, Comparer&lt;int&gt;&gt;(values, Comparer&lt;int&gt;.Default); // 2
    /// // values is now [1, 2, 3].
    /// </code>
    /// </example>
    /// <inheritdoc cref="Median{T, TResult}(ReadOnlySpan{T}, MedianMethod)" path="/exception"/>
    public static TResult MedianInPlace<T, TResult, TComparer>(
        Span<T> span,
        TComparer comparer,
        MedianMethod median = MedianMethod.MeanOfMiddleTwo)
        where T : struct, INumber<T>
        where TResult : struct, INumberBase<TResult>
        where TComparer : IComparer<T>
    {
        return Median<T, TResult, TComparer>(span, comparer, median);
    }

    /// <summary>
    /// Returns the median in the supplied order. A missing value is detected before sorting. Otherwise this overload
    /// sorts <paramref name="span"/> in place. Prefer
    /// <see cref="MedianInPlace{T, TResult, TComparer}(Span{T}, TComparer, MedianMethod)"/>, which does the same and says
    /// so in its name.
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
            _ => Reduction.MeanOfTwo(TResult.CreateChecked(span[mid - 1]), TResult.CreateChecked(span[mid])),
        };
    }

    // Only signed types whose values can round on conversion to double need the original pair.
    private static bool NeedsOriginalPair<T>() =>
        typeof(T) == typeof(long) || typeof(T) == typeof(NaInt<long>)
        || typeof(T) == typeof(Int128) || typeof(T) == typeof(NaInt<Int128>)
        || (IntPtr.Size == 8 && (typeof(T) == typeof(nint) || typeof(T) == typeof(NaInt<nint>)))
        || typeof(T) == typeof(BigInteger) || typeof(T) == typeof(decimal)
        || NumericsNumberHelper.IsDecimalFloatingPoint<T>();

    private static double MidpointAsDouble<T>(T a, T b)
        where T : struct, INumberBase<T>
    {
        if (NeedsOriginalPair<T>() && T.IsNegative(a) != T.IsNegative(b) && T.IsFinite(a) && T.IsFinite(b))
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

        return Reduction.MeanOfTwo(double.CreateChecked(a), double.CreateChecked(b));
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
}
