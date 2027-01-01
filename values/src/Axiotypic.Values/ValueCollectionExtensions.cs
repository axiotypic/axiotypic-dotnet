// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;

namespace Axiotypic.Values;

/// <summary>
/// Extension methods over collections of <see cref="IValue{TValue, T}"/> instances.
/// </summary>
/// <remarks>
/// The sums and averages accept only wrappers that implement <see cref="IAdditionOperators{TSelf, TOther, TResult}"/>,
/// because adding values such as identifiers means nothing. They add the underlying values in a checked context and do not
/// call the wrapper's operator.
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
    /// Computes the average of the underlying primitives in the source, accumulating
    /// the running total in <typeparamref name="TAccumulator"/> to limit overflow risk.
    /// An integer accumulator or result is truncated toward zero.
    /// </summary>
    /// <exception cref="InvalidOperationException">The source is empty.</exception>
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
    /// Computes the average of the underlying primitives in the span, accumulating
    /// the running total in <typeparamref name="TAccumulator"/> to limit overflow risk.
    /// An integer accumulator or result is truncated toward zero.
    /// </summary>
    /// <exception cref="InvalidOperationException">The span is empty.</exception>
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
    /// Integer division truncates toward zero.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The span is empty.</exception>
    /// <exception cref="OverflowException">The sum or the count does not fit in <typeparamref name="T"/>.</exception>
    public static T AveragePrimitives<TValue, T>(ReadOnlySpan<TValue> span)
        where T : struct, INumber<T>
        where TValue : struct, IValue<TValue, T>, IAdditionOperators<TValue, TValue, TValue>
    {
        return AveragePrimitives<TValue, T, T>(span);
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
