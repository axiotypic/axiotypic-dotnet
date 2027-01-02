// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;

namespace Axiotypic.Values;

/// <summary>
/// Extension methods over collections of <see cref="IValue{TValue, T}"/> instances.
/// </summary>
/// <remarks>
/// The sums and <c>AveragePrimitives</c> accept only wrappers that implement
/// <see cref="IAdditionOperators{TSelf, TOther, TResult}"/>, because adding values such as identifiers means nothing. They
/// add the underlying values in a checked context and do not call the wrapper's operator. <c>Average</c> accepts any value
/// type, and adds the numbers that its selector returns.
/// </remarks>
public static class ValueCollectionExtensions
{
    /// <summary>
    /// Computes the sum of the underlying primitives in the source and returns the result
    /// as a <typeparamref name="TValue"/>.
    /// </summary>
    /// <remarks>
    /// Only the total is checked, so a partial sum can be a number that <typeparamref name="TValue"/> rejects.
    /// An empty source gives the value for zero.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The total is not a valid <typeparamref name="TValue"/>, which
    /// includes zero for an empty source if <typeparamref name="TValue"/> rejects zero. A hand-written
    /// <typeparamref name="TValue"/> may throw another exception.</exception>
    /// <exception cref="OverflowException">An integer or decimal partial sum does not fit in
    /// <typeparamref name="T"/>.</exception>
    public static TValue Sum<TValue, T>(this IEnumerable<TValue> source)
        where T : struct, INumber<T>
        where TValue : struct, IValue<TValue, T>, IAdditionOperators<TValue, TValue, TValue>
    {
        return TValue.FromValue(source.SumPrimitives<TValue, T>());
    }

    /// <summary>
    /// Computes the sum of the underlying primitives in the span and returns the result
    /// as a <typeparamref name="TValue"/>.
    /// </summary>
    /// <remarks>
    /// Only the total is checked, so a partial sum can be a number that <typeparamref name="TValue"/> rejects.
    /// An empty span gives the value for zero.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The total is not a valid <typeparamref name="TValue"/>, which
    /// includes zero for an empty span if <typeparamref name="TValue"/> rejects zero. A hand-written
    /// <typeparamref name="TValue"/> may throw another exception.</exception>
    /// <exception cref="OverflowException">An integer or decimal partial sum does not fit in
    /// <typeparamref name="T"/>.</exception>
    public static TValue Sum<TValue, T>(ReadOnlySpan<TValue> span)
        where T : struct, INumber<T>
        where TValue : struct, IValue<TValue, T>, IAdditionOperators<TValue, TValue, TValue>
    {
        return TValue.FromValue(SumPrimitives<TValue, T>(span));
    }

    /// <summary>
    /// Computes the sum of the underlying primitives in the source.
    /// </summary>
    /// <remarks>
    /// The sum uses <typeparamref name="T"/> throughout. An empty source gives zero.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    /// <exception cref="OverflowException">An integer or decimal partial sum does not fit in
    /// <typeparamref name="T"/>.</exception>
    public static T SumPrimitives<TValue, T>(this IEnumerable<TValue> source)
        where T : struct, INumber<T>
        where TValue : struct, IValue<TValue, T>, IAdditionOperators<TValue, TValue, TValue>
    {
        if (source.TryGetSpan(out var span))
        {
            return SumPrimitives<TValue, T>(span);
        }

        var sum = T.Zero;

        foreach (var value in source)
        {
            checked
            {
                sum += TValue.ConvertTo(value);
            }
        }

        return sum;
    }

    /// <summary>
    /// Computes the sum of the underlying primitives in the span.
    /// </summary>
    /// <remarks>
    /// The sum uses <typeparamref name="T"/> throughout. An empty span gives zero.
    /// </remarks>
    /// <exception cref="OverflowException">An integer or decimal partial sum does not fit in
    /// <typeparamref name="T"/>.</exception>
    public static T SumPrimitives<TValue, T>(ReadOnlySpan<TValue> span)
        where T : struct, INumber<T>
        where TValue : struct, IValue<TValue, T>, IAdditionOperators<TValue, TValue, TValue>
    {
        var sum = T.Zero;

        foreach (var value in span)
        {
            checked
            {
                sum += TValue.ConvertTo(value);
            }
        }

        return sum;
    }

    /// <summary>
    /// Computes the average of the underlying primitives in the source and returns it as a <typeparamref name="T"/>.
    /// If <typeparamref name="T"/> is an integer, the fraction is lost: the average of 1 and 2 is 1.
    /// </summary>
    /// <typeparam name="TValue">The type of the values.</typeparam>
    /// <typeparam name="T">The underlying type, which is also the type of the result.</typeparam>
    /// <typeparam name="TAccumulator">
    /// The type used to add and divide. It does not change the type of the result.
    /// </typeparam>
    /// <remarks>
    /// <para>
    /// Use this method when the result must have the type of the underlying values. For a mean with its fraction, use
    /// <see cref="Enumerable.Average{TSource}(IEnumerable{TSource}, Func{TSource, int})"/>, as in
    /// <c>values.Average(static v => (int)v)</c>.
    /// </para>
    /// <para>
    /// Each value is converted to <typeparamref name="TAccumulator"/>, added, and divided by the count in that type. The
    /// quotient is then converted to <typeparamref name="T"/>. A wider accumulator makes overflow less likely, but the sum
    /// can still be too large for it. For <see cref="int"/> values, use <see cref="long"/>, which overflows only after more
    /// than four billion values.
    /// </para>
    /// <para>
    /// Every conversion to an integer and every integer division truncates toward zero. So a <see cref="double"/>
    /// accumulator does not keep the fraction if <typeparamref name="T"/> is an integer, and an integer accumulator drops
    /// the fraction of every value.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The source is empty.</exception>
    /// <exception cref="OverflowException">
    /// A value, the sum or the count does not fit in <typeparamref name="TAccumulator"/>, or the result does not fit in
    /// <typeparamref name="T"/>.
    /// </exception>
    public static T AveragePrimitives<TValue, T, TAccumulator>(this IEnumerable<TValue> source)
        where T : struct, INumber<T>
        where TValue : struct, IValue<TValue, T>, IAdditionOperators<TValue, TValue, TValue>
        where TAccumulator : struct, INumber<TAccumulator>
    {
        if (source.TryGetSpan(out var span))
        {
            return AveragePrimitives<TValue, T, TAccumulator>(span);
        }

        using (var e = source.GetEnumerator())
        {
            if (!e.MoveNext())
            {
                ThrowHelper.ThrowInvalidOperationException();
            }

            var sum = TAccumulator.CreateChecked(TValue.ConvertTo(e.Current));

            long count = 1;

            while (e.MoveNext())
            {
                checked
                {
                    sum += TAccumulator.CreateChecked(TValue.ConvertTo(e.Current));
                }

                count++;
            }

            return T.CreateChecked(sum / TAccumulator.CreateChecked(count));
        }
    }

    /// <summary>
    /// Computes the average of the underlying primitives in the span and returns it as a <typeparamref name="T"/>.
    /// If <typeparamref name="T"/> is an integer, the fraction is lost: the average of 1 and 2 is 1.
    /// </summary>
    /// <typeparam name="TValue">The type of the values.</typeparam>
    /// <typeparam name="T">The underlying type, which is also the type of the result.</typeparam>
    /// <typeparam name="TAccumulator">
    /// The type used to add and divide. It does not change the type of the result.
    /// </typeparam>
    /// <remarks>
    /// <para>
    /// Use this method when the result must have the type of the underlying values. For a mean with its fraction, use
    /// <see cref="Average{TValue}(ReadOnlySpan{TValue}, Func{TValue, int})"/>.
    /// </para>
    /// <para>
    /// Each value is converted to <typeparamref name="TAccumulator"/>, added, and divided by the count in that type. The
    /// quotient is then converted to <typeparamref name="T"/>. A wider accumulator makes overflow less likely, but the sum
    /// can still be too large for it. The sum of <see cref="int"/> values in a span always fits in a <see cref="long"/>, because
    /// the length of a span is limited.
    /// </para>
    /// <para>
    /// Every conversion to an integer and every integer division truncates toward zero. So a <see cref="double"/>
    /// accumulator does not keep the fraction if <typeparamref name="T"/> is an integer, and an integer accumulator drops
    /// the fraction of every value.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">The span is empty.</exception>
    /// <exception cref="OverflowException">
    /// A value, the sum or the count does not fit in <typeparamref name="TAccumulator"/>, or the result does not fit in
    /// <typeparamref name="T"/>.
    /// </exception>
    public static T AveragePrimitives<TValue, T, TAccumulator>(ReadOnlySpan<TValue> span)
        where T : struct, INumber<T>
        where TValue : struct, IValue<TValue, T>, IAdditionOperators<TValue, TValue, TValue>
        where TAccumulator : struct, INumber<TAccumulator>
    {
        if (span.IsEmpty)
        {
            ThrowHelper.ThrowInvalidOperationException();
        }

        // Start with the first value, as the enumerator does. Adding positive zero first
        // would lose the sign when every value is negative zero.
        var sum = TAccumulator.CreateChecked(TValue.ConvertTo(span[0]));

        foreach (var value in span[1..])
        {
            checked
            {
                sum += TAccumulator.CreateChecked(TValue.ConvertTo(value));
            }
        }

        return T.CreateChecked(sum / TAccumulator.CreateChecked(span.Length));
    }

    /// <summary>
    /// Computes the average of the underlying primitives in the span.
    /// </summary>
    /// <remarks>
    /// The sum and the count use <typeparamref name="T"/>. Choose a wider accumulator if either can overflow.
    /// Integer division truncates toward zero, so the average of the integers 1 and 2 is 1. For a mean with its fraction, use
    /// <see cref="Average{TValue}(ReadOnlySpan{TValue}, Func{TValue, int})"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The span is empty.</exception>
    /// <exception cref="OverflowException">The sum or the count does not fit in <typeparamref name="T"/>.</exception>
    public static T AveragePrimitives<TValue, T>(ReadOnlySpan<TValue> span)
        where T : struct, INumber<T>
        where TValue : struct, IValue<TValue, T>, IAdditionOperators<TValue, TValue, TValue>
    {
        return AveragePrimitives<TValue, T, T>(span);
    }

    /// <summary>
    /// Computes the mean of the integers that <paramref name="selector"/> returns, with its fraction.
    /// The mean of 1 and 2 is 1.5.
    /// </summary>
    /// <typeparam name="TValue">The type of the values.</typeparam>
    /// <param name="span">The values.</param>
    /// <param name="selector">Gets the number from a value. Any exception it throws reaches the caller.</param>
    /// <returns>The mean. The sum is exact. It is rounded to a <see cref="double"/> and then divided by the count.</returns>
    /// <remarks>
    /// The span form of <see cref="Enumerable.Average{TSource}(IEnumerable{TSource}, Func{TSource, int})"/>, with the same
    /// result. Use that method for arrays, lists and other sequences.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="selector"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The span is empty.</exception>
    public static double Average<TValue>(ReadOnlySpan<TValue> span, Func<TValue, int> selector)
        where TValue : struct
    {
        // A span holds too few values for the sum to overflow a long.
        return Average<TValue, int, long, double>(span, selector);
    }

    /// <summary>
    /// Computes the mean of the integers that <paramref name="selector"/> returns, with its fraction.
    /// </summary>
    /// <typeparam name="TValue">The type of the values.</typeparam>
    /// <param name="span">The values.</param>
    /// <param name="selector">Gets the number from a value. Any exception it throws reaches the caller.</param>
    /// <returns>The mean. The sum is exact. It is rounded to a <see cref="double"/> and then divided by the count.</returns>
    /// <remarks>
    /// The span form of <see cref="Enumerable.Average{TSource}(IEnumerable{TSource}, Func{TSource, long})"/>. The results
    /// are the same, except that a sum too large for a <see cref="long"/> does not overflow here. To keep more digits of
    /// large integers than a <see cref="double"/> holds, return a <see cref="decimal"/> from the selector.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="selector"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The span is empty.</exception>
    public static double Average<TValue>(ReadOnlySpan<TValue> span, Func<TValue, long> selector)
        where TValue : struct
    {
        return Average<TValue, long, Int128, double>(span, selector);
    }

    /// <summary>
    /// Computes the mean of the numbers that <paramref name="selector"/> returns.
    /// </summary>
    /// <typeparam name="TValue">The type of the values.</typeparam>
    /// <param name="span">The values.</param>
    /// <param name="selector">Gets the number from a value. Any exception it throws reaches the caller.</param>
    /// <returns>The mean, calculated as a <see cref="double"/> and then rounded to a <see cref="float"/>.</returns>
    /// <remarks>
    /// The span form of <see cref="Enumerable.Average{TSource}(IEnumerable{TSource}, Func{TSource, float})"/>, with the same
    /// result. The mean of negative zeros is negative zero.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="selector"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The span is empty.</exception>
    public static float Average<TValue>(ReadOnlySpan<TValue> span, Func<TValue, float> selector)
        where TValue : struct
    {
        return (float)Average<TValue, float, double, double>(span, selector);
    }

    /// <summary>
    /// Computes the mean of the numbers that <paramref name="selector"/> returns.
    /// </summary>
    /// <typeparam name="TValue">The type of the values.</typeparam>
    /// <param name="span">The values.</param>
    /// <param name="selector">Gets the number from a value. Any exception it throws reaches the caller.</param>
    /// <returns>The mean, or an infinity if the sum is too large for a <see cref="double"/>.</returns>
    /// <remarks>
    /// The span form of <see cref="Enumerable.Average{TSource}(IEnumerable{TSource}, Func{TSource, double})"/>, with the
    /// same result. Each addition rounds. The mean of negative zeros is negative zero.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="selector"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The span is empty.</exception>
    public static double Average<TValue>(ReadOnlySpan<TValue> span, Func<TValue, double> selector)
        where TValue : struct
    {
        return Average<TValue, double, double, double>(span, selector);
    }

    /// <summary>
    /// Computes the mean of the numbers that <paramref name="selector"/> returns, in decimal arithmetic throughout.
    /// </summary>
    /// <typeparam name="TValue">The type of the values.</typeparam>
    /// <param name="span">The values.</param>
    /// <param name="selector">Gets the number from a value. Any exception it throws reaches the caller.</param>
    /// <returns>The mean.</returns>
    /// <remarks>
    /// The span form of <see cref="Enumerable.Average{TSource}(IEnumerable{TSource}, Func{TSource, decimal})"/>, with the
    /// same result. The numbers are added in order. Each addition and the division round if the exact result needs more
    /// digits than a <see cref="decimal"/> holds. So a small number added to a very large one can be lost.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="selector"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The span is empty.</exception>
    /// <exception cref="OverflowException">The sum does not fit in a <see cref="decimal"/>.</exception>
    public static decimal Average<TValue>(ReadOnlySpan<TValue> span, Func<TValue, decimal> selector)
        where TValue : struct
    {
        return Average<TValue, decimal, decimal, decimal>(span, selector);
    }

    // Adds in TAccumulator and divides in TResult, so an integer sum still gives a fractional mean.
    private static TResult Average<TValue, T, TAccumulator, TResult>(ReadOnlySpan<TValue> span, Func<TValue, T> selector)
        where TValue : struct
        where T : struct, INumber<T>
        where TAccumulator : struct, INumber<TAccumulator>
        where TResult : struct, INumber<TResult>
    {
        ArgumentNullException.ThrowIfNull(selector);

        if (span.IsEmpty)
        {
            ThrowHelper.ThrowInvalidOperationException("The span is empty, so it has no mean.");
        }

        // Start with the first value, to keep the sign when every value is negative zero.
        var sum = TAccumulator.CreateChecked(selector(span[0]));

        foreach (var value in span[1..])
        {
            checked
            {
                sum += TAccumulator.CreateChecked(selector(value));
            }
        }

        return TResult.CreateChecked(sum) / TResult.CreateChecked(span.Length);
    }

    // Adapted from https://github.com/dotnet/runtime/blob/da1da02bbd2cb54490b7fc22f43ec32f5f302615/src/libraries/System.Linq/src/System/Linq/Enumerable.cs#L27
    // Copyright (c) .NET Foundation and Contributors. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.

    /// <summary>Validates that source is not null and then tries to extract a span from the source.</summary>
    private static bool TryGetSpan<TSource>(this IEnumerable<TSource> source, out ReadOnlySpan<TSource> span)
        // Keep the value-type constraint until reference-type use has been measured.
        where TSource : struct
    {
        ArgumentNullException.ThrowIfNull(source);

        // Exact type checks, so compatible but differently typed arrays fall back to enumeration.

        var result = true;

        if (source.GetType() == typeof(TSource[]))
        {
            span = (TSource[])source;
        }
        else if (source.GetType() == typeof(List<TSource>))
        {
            span = CollectionsMarshal.AsSpan((List<TSource>)source);
        }
        else
        {
            span = default;
            result = false;
        }

        return result;
    }
}
