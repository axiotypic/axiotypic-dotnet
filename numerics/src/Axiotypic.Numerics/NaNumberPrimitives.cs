// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Axiotypic.Numerics;

/// <summary>
/// SIMD-friendly element-wise primitives over <see cref="NaInt{T}"/> spans. Operations
/// reinterpret the spans as raw underlying values via
/// <see cref="MemoryMarshal.Cast{TFrom, TTo}(ReadOnlySpan{TFrom})"/> so that the
/// underlying <see cref="TensorPrimitives"/> kernels run unchanged when no input is the
/// NA sentinel (<see cref="NaInt{T}.Sentinel"/>). Results follow <see cref="NaInt{T}"/>'s
/// own operators: NA in gives NA out, arithmetic wraps as the underlying type's does,
/// and a result that would equal the sentinel throws <see cref="OverflowException"/>
/// rather than read as NA.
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

        var xv = AsValues(x);
        var yv = AsValues(y);
        var dv = AsValues(destination);

        ThrowIfPartlyOverlapping(xv, dv, nameof(x));
        ThrowIfPartlyOverlapping(yv, dv, nameof(y));

        var sentinel = NaInt<T>.Sentinel;

        // Find NA inputs before writing: the destination may be an input, so its NA would be
        // overwritten by the sum before a later mask could read it.
        if (!xv.Contains(sentinel) && !yv.Contains(sentinel))
        {
            TensorPrimitives.Add(xv, yv, dv);

            var index = dv.IndexOf(sentinel);

            if (index >= 0)
            {
                ThrowSentinelSum<T>(index);
            }

            return;
        }

        // Each position reads both inputs before writing, so a destination that is an input is safe.
        for (var i = 0; i < dv.Length; i++)
        {
            var xi = xv[i];
            var yi = yv[i];

            if (xi == sentinel || yi == sentinel)
            {
                dv[i] = sentinel;
                continue;
            }

            var sum = xi + yi;

            if (sum == sentinel)
            {
                ThrowSentinelSum<T>(i);
            }

            dv[i] = sum;
        }
    }

    /// <summary>Adds two rank-one tensors of the same length. Only an exact input view may be used in place.</summary>
    /// <inheritdoc cref="Add{T}(ReadOnlySpan{NaInt{T}}, ReadOnlySpan{NaInt{T}}, Span{NaInt{T}})"/>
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

    // TensorPrimitives allows only exact overlap, and the element-wise path relies on the same rule.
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

        var values = AsValues(sequence);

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

    // NaInt<T> is a sequential struct whose one instance field is a T, so the two have the same size
    // and layout, and every T is a valid NaInt<T>, with the sentinel standing for NA.

    private static ReadOnlySpan<T> AsValues<T>(ReadOnlySpan<NaInt<T>> span)
        where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
    {
        // SAFETY: NaInt<T> and T have the same layout (above). The view keeps the span's bounds and lifetime.
        unsafe
        {
            return MemoryMarshal.Cast<NaInt<T>, T>(span);
        }
    }

    private static Span<T> AsValues<T>(Span<NaInt<T>> span)
        where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
    {
        // SAFETY: as above, and any T written through the view is a valid NaInt<T>.
        unsafe
        {
            return MemoryMarshal.Cast<NaInt<T>, T>(span);
        }
    }
}
