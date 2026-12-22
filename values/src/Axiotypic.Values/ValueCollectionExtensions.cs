// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;

namespace Axiotypic.Values;

/// <summary>
/// Extension methods over collections of <see cref="IValue{TValue, T}"/> instances.
/// </summary>
public static class ValueCollectionExtensions
{
    /// <summary>
    /// Projects each <typeparamref name="TValue"/> in the source to its underlying
    /// primitive of type <typeparamref name="T"/> and returns the result as an array.
    /// </summary>
    public static T[] ToPrimitiveArray<TValue, T>(this IEnumerable<TValue> collection)
        where T : IEquatable<T>
        where TValue : struct, IValue<TValue, T>
    {
        return [.. collection.Select(TValue.ConvertTo)];
    }

#pragma warning disable CA1002 // Do not expose generic lists
    /// <summary>
    /// Projects each <typeparamref name="TValue"/> in the source to its underlying
    /// primitive of type <typeparamref name="T"/> and returns the result as a <see cref="List{T}"/>.
    /// </summary>
    public static List<T> ToPrimitiveList<TValue, T>(this IEnumerable<TValue> collection)
#pragma warning restore CA1002 // Do not expose generic lists
        where T : IEquatable<T>
        where TValue : struct, IValue<TValue, T>
    {
        return [.. collection.Select(TValue.ConvertTo)];
    }

    /// <summary>
    /// Returns the number of elements in the source collection.
    /// </summary>
    public static int Count<TValue, T>(this IEnumerable<TValue> collection)
        where T : IEquatable<T>
        where TValue : struct, IValue<TValue, T>
    {
        return collection.Count();
    }

    /// <summary>
    /// Computes the sum of the underlying primitives in the source and returns the result
    /// as a <typeparamref name="TValue"/>.
    /// </summary>
    public static TValue Sum<TValue, T>(this IEnumerable<TValue> source)
        where T : struct, INumber<T>
        where TValue : struct, IAddableValue<TValue, T>
    {
        return TValue.FromValue(source.SumPrimitives<TValue, T>());
    }

    /// <summary>
    /// Computes the sum of the underlying primitives in the span and returns the result
    /// as a <typeparamref name="TValue"/>.
    /// </summary>
    public static TValue Sum<TValue, T>(ReadOnlySpan<TValue> span)
        where T : struct, INumber<T>
        where TValue : struct, IAddableValue<TValue, T>
    {
        return TValue.FromValue(SumPrimitives<TValue, T>(span));
    }

    /// <summary>
    /// Computes the sum of the underlying primitives in the source.
    /// </summary>
    public static T SumPrimitives<TValue, T>(this IEnumerable<TValue> source)
        where T : struct, INumber<T>
        where TValue : struct, IAddableValue<TValue, T>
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
    public static T SumPrimitives<TValue, T>(ReadOnlySpan<TValue> span)
        where T : struct, INumber<T>
        where TValue : struct, IAddableValue<TValue, T>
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
    /// An integer accumulator or result is truncated towards zero.
    /// </summary>
    /// <exception cref="InvalidOperationException">The source is empty.</exception>
    public static T AveragePrimitives<TValue, T, TAccumulator>(this IEnumerable<TValue> source)
        where T : struct, INumber<T>
        where TValue : struct, IAddableValue<TValue, T>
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
    /// An integer accumulator or result is truncated towards zero.
    /// </summary>
    /// <exception cref="InvalidOperationException">The span is empty.</exception>
    public static T AveragePrimitives<TValue, T, TAccumulator>(ReadOnlySpan<TValue> span)
        where T : struct, INumber<T>
        where TValue : struct, IAddableValue<TValue, T>
        where TAccumulator : struct, INumber<TAccumulator>
    {
        if (span.IsEmpty)
        {
            ThrowHelper.ThrowInvalidOperationException();
        }

        var sum = TAccumulator.Zero;

        foreach (var value in span)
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
    /// The sum and the count are held in <typeparamref name="T"/>, so a small integer type can overflow. The overload with
    /// an accumulator type avoids this. The average of an integer type is truncated towards zero.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The span is empty.</exception>
    /// <exception cref="OverflowException">The sum or the count does not fit in <typeparamref name="T"/>.</exception>
    public static T AveragePrimitives<TValue, T>(ReadOnlySpan<TValue> span)
        where T : struct, INumber<T>
        where TValue : struct, IAddableValue<TValue, T>
    {
        if (span.IsEmpty)
        {
            ThrowHelper.ThrowInvalidOperationException();
        }

        return T.CreateChecked(SumPrimitives<TValue, T>(span) / T.CreateChecked(span.Length));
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
