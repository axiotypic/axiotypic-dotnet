// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

/// <summary>
/// Operations over spans of <see cref="NaInt{T}"/> that use vectors. The results are those of the
/// <see cref="NaInt{T}"/> operators: an NA input gives NA, arithmetic wraps as it does in the wrapped type, and a result
/// equal to <see cref="NaInt{T}.Sentinel"/> throws <see cref="OverflowException"/>.
/// </summary>
public static class NaNumberPrimitives
{
    /// <summary>
    /// Computes element-wise <paramref name="x"/> + <paramref name="y"/> into
    /// <paramref name="destination"/>, as <see cref="NaInt{T}"/>'s <c>+</c> operator does for
    /// each position. Positions where either input is NA produce NA.
    /// </summary>
    /// <remarks>
    /// <paramref name="destination"/> may be <paramref name="x"/> or <paramref name="y"/> itself,
    /// but may not overlap either at any other offset.
    /// </remarks>
    /// <typeparam name="T">The underlying integer type.</typeparam>
    /// <exception cref="NumericsArgumentException">The three spans don't share the same length,
    /// or <paramref name="destination"/> overlaps an input without starting at the same element.</exception>
    /// <exception cref="OverflowException">The sum of two non-NA values equals
    /// <see cref="NaInt{T}.Sentinel"/>. <paramref name="destination"/>'s contents are then
    /// unspecified.</exception>
    public static void Add<T>(ReadOnlySpan<NaInt<T>> x, ReadOnlySpan<NaInt<T>> y, Span<NaInt<T>> destination)
        where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
    {
        NumericsArgumentException.ThrowIfNotEqualLength(x, y, destination);

        var xv = SpanViews.As<NaInt<T>, T>(x);
        var yv = SpanViews.As<NaInt<T>, T>(y);
        var dv = SpanViews.As<NaInt<T>, T>(destination);

        ThrowIfPartlyOverlapping(xv, dv, nameof(x));
        ThrowIfPartlyOverlapping(yv, dv, nameof(y));

        var sentinel = NaInt<T>.Sentinel;

        var i = 0;

        // Each step reads both inputs before it writes, so the destination can be an input. A sum equal to the sentinel
        // ends the vector loop, and the scalar loop then finds the element.
        if (Vector.IsHardwareAccelerated && Vector<T>.IsSupported)
        {
            var na = new Vector<T>(sentinel);
            for (; i <= dv.Length - Vector<T>.Count; i += Vector<T>.Count)
            {
                var left = new Vector<T>(xv[i..]);
                var right = new Vector<T>(yv[i..]);
                var missing = Vector.Equals(left, na) | Vector.Equals(right, na);
                var sums = Vector.ConditionalSelect(missing, na, left + right);
                if (Vector.Equals(sums, na) != missing)
                {
                    break;
                }

                sums.CopyTo(dv[i..]);
            }
        }

        for (; i < dv.Length; i++)
        {
            if (xv[i] == sentinel || yv[i] == sentinel)
            {
                dv[i] = sentinel;
                continue;
            }

            var sum = xv[i] + yv[i];
            if (sum == sentinel)
            {
                ThrowSentinelSum<T>(i);
            }

            dv[i] = sum;
        }
    }

    /// <summary>Adds two rank-one tensors of the same length. Only an exact input view may be used in place.</summary>
    /// <inheritdoc cref="Add{T}(ReadOnlySpan{NaInt{T}}, ReadOnlySpan{NaInt{T}}, Span{NaInt{T}})"/>
    /// <exception cref="NumericsArgumentException">A tensor does not have rank one, the lengths differ, elements of
    /// <paramref name="destination"/> share an address, or it overlaps an input without being the same view.</exception>
    [OverloadResolutionPriority(-1)]
    public static void Add<T>(
        ReadOnlyTensorSpan<NaInt<T>> x, ReadOnlyTensorSpan<NaInt<T>> y, TensorSpan<NaInt<T>> destination)
        where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
    {
        var length = TensorViews.VectorLength(x);
        if (TensorViews.VectorLength(y) != length || TensorViews.VectorLength<NaInt<T>>(destination) != length)
        {
            NumericsArgumentException.Throw("The tensors must have the same length.");
        }

        if (length == 0)
        {
            return;
        }

        TensorViews.ValidateDestination(destination);
        // When all three views are contiguous the span kernel checks overlap itself.
        if (!x.IsDense || !y.IsDense || !destination.IsDense)
        {
            ThrowIfPartlyOverlapping(x, destination, nameof(x));
            ThrowIfPartlyOverlapping(y, destination, nameof(y));
        }

        using var first = new TensorSample<NaInt<T>>(x);
        using var second = new TensorSample<NaInt<T>>(y);
        using var output = new TensorOutput<NaInt<T>>(destination);
        Add(first.Values, second.Values, output.Values);
        output.Commit();
    }

    // Rank-one strides are nonnegative. Walk both views in address order so disjoint columns of
    // the same array are allowed, and reject any partial overlap before writing the first result.
    private static void ThrowIfPartlyOverlapping<T>(
        ReadOnlyTensorSpan<T> input, TensorSpan<T> destination, string inputName)
    {
        var last = input.FlattenedLength - 1;
        if (Unsafe.IsAddressLessThan(in input[last], in destination[0])
            || Unsafe.IsAddressLessThan(in destination[last], in input[0])
            || (Unsafe.AreSame(in input[0], in destination[0])
                && (last == 0 || input.Strides[0] == destination.Strides[0])))
        {
            return;
        }

        var i = 0;
        var j = 0;
        while (i < input.FlattenedLength && j < destination.FlattenedLength)
        {
            if (Unsafe.AreSame(in input[i], in destination[j]))
            {
                throw new NumericsArgumentException(
                    $"The destination may overlap {inputName} only in place.", nameof(destination));
            }

            if (Unsafe.IsAddressLessThan(in input[i], in destination[j]))
            {
                i++;
            }
            else
            {
                j++;
            }
        }
    }

    /// <summary>Sums a rank-one tensor, checking the final sum for a collision with the NA sentinel.</summary>
    /// <inheritdoc cref="Sum{T}(ReadOnlySpan{NaInt{T}})"/>
    [OverloadResolutionPriority(-1)]
    public static NaInt<T> Sum<T>(ReadOnlyTensorSpan<NaInt<T>> sequence)
        where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
    {
        using var sample = new TensorSample<NaInt<T>>(sequence);
        return Sum(sample.Values);
    }

    // A result must not overwrite an input that has not been read, so only an exact overlap is allowed.
    private static void ThrowIfPartlyOverlapping<T>(ReadOnlySpan<T> input, ReadOnlySpan<T> destination, string inputName)
    {
        if (input.Overlaps(destination, out var elementOffset) && elementOffset != 0)
        {
            throw new NumericsArgumentException(
                $"The destination may overlap {inputName} only if both start at the same element.",
                nameof(destination));
        }
    }

    [DoesNotReturn]
    private static void ThrowSentinelSum<T>(int index)
        where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
    {
        throw new OverflowException(
            $"NaInt<{typeof(T).Name}> addition at index {index} produced the NA sentinel value ({NaInt<T>.Sentinel}); the result is not representable.");
    }

    /// <summary>
    /// Returns the sum of <paramref name="sequence"/>. If any element is NA, the
    /// result is NA; if the sequence is empty, the result is zero.
    /// </summary>
    /// <remarks>
    /// The sum wraps as <typeparamref name="T"/>'s does. Only the final sum is checked against
    /// the sentinel, because the vectorized sum adds in no fixed order.
    /// </remarks>
    /// <exception cref="OverflowException">The sum equals <see cref="NaInt{T}.Sentinel"/>.</exception>
    public static NaInt<T> Sum<T>(ReadOnlySpan<NaInt<T>> sequence)
        where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
    {
        if (sequence.IsEmpty)
        {
            return T.Zero;
        }

        if (sequence.Length == 1)
        {
            return sequence[0];
        }

        var values = SpanViews.As<NaInt<T>, T>(sequence);

        if (values.Contains(NaInt<T>.Sentinel))
        {
            return NaInt<T>.Na;
        }

        var sum = TensorPrimitives.Sum(values);

        return sum == NaInt<T>.Sentinel
            ? throw new OverflowException(
                $"NaInt<{typeof(T).Name}> sum produced the NA sentinel value ({NaInt<T>.Sentinel}); the result is not representable.")
            : sum;
    }
}
