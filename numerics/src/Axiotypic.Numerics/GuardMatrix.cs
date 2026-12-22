// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CommunityToolkit.HighPerformance;

namespace Axiotypic.Numerics;

internal static class GuardMatrix
{
    // The distance and triangular solve kernels have already checked for rank two.
    public static void EnsureNoOverlap<T>(in ReadOnlyTensorSpan<T> input, Span<double> destination)
        where T : struct => EnsureNoOverlap(input, destination, stackalloc nint[2]);

    // Use the caller's index workspace to check every input dimension for overlap,
    // allowing the output to use padding between logical elements.
    public static void EnsureNoOverlap<T>(in ReadOnlyTensorSpan<T> input, Span<double> destination, Span<nint> index)
        where T : struct
    {
        if (destination.IsEmpty || input.IsEmpty || RuntimeHelpers.IsReferenceOrContainsReferences<T>())
        {
            return;
        }

        // Compare against the two extreme addresses first. Only a shared range needs
        // a full traversal to distinguish the logical elements from padding.
        for (var i = 0; i < index.Length; i++)
        {
            index[i] = input.Strides[i] < 0 ? input.Lengths[i] - 1 : 0;
        }

        if (EndsBefore(in destination[^1], in input[index]))
        {
            return;
        }

        for (var i = 0; i < index.Length; i++)
        {
            index[i] = input.Strides[i] < 0 ? 0 : input.Lengths[i] - 1;
        }

        if (EndsBefore(in input[index], in destination[0]))
        {
            return;
        }

        index.Clear();
        do
        {
            ref readonly var element = ref input[index];
            if (!EndsBefore(in element, in destination[0]) && !EndsBefore(in destination[^1], in element))
            {
                throw new NumericsArgumentException("The output must not overlap an input.", nameof(destination));
            }
        }
        while (TensorViews.Advance(index, input.Lengths));
    }

    // A shared buffer may be viewed through different numeric types. Compare the last byte of
    // the first element with the first byte of the second without taking any unmanaged pointers.
    private static bool EndsBefore<T, U>(in T first, in U second) where T : struct where U : struct
    {
        // Neither type contains references. Only the addresses of the byte views are used.
        unsafe
        {
            var x = MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in first));
            var y = MemoryMarshal.AsBytes(new ReadOnlySpan<U>(in second));
            return Unsafe.IsAddressLessThan(in x[^1], in y[0]);
        }
    }

    // TensorPrimitives checks overlap within each row. A strided destination
    // can also overwrite a different input row, so check before any writes.
    public static void EnsureNoPartialOverlap<T>(ReadOnlySpan2D<T> input, ReadOnlySpan2D<T> destination)
    {
        if (input.IsEmpty || destination.IsEmpty || input == destination)
        {
            return;
        }

        // The managed references stay valid across collections. Relative
        // addresses matter only for views that share a backing buffer.
        if (Unsafe.IsAddressLessThan(in input[input.Height - 1, input.Width - 1], in destination[0, 0])
            || Unsafe.IsAddressLessThan(in destination[destination.Height - 1, destination.Width - 1], in input[0, 0]))
        {
            return;
        }

        // Both views have rows in increasing address order. Discard the earlier
        // of each disjoint pair, allowing e.g. two columns of the same matrix.
        var i = 0;
        var j = 0;
        while (i < input.Height && j < destination.Height)
        {
            var source = input.GetRowSpan(i);
            var target = destination.GetRowSpan(j);
            if (source.Overlaps(target))
            {
                throw new ArgumentException("The destination may overlap an input only in place.", nameof(destination));
            }

            if (Unsafe.IsAddressLessThan(in source[0], in target[0]))
            {
                i++;
            }
            else
            {
                j++;
            }
        }
    }

    public static bool HaveSameDimensions<T>(ReadOnlySpan2D<T> x, ReadOnlySpan2D<T> y)
    {
        return x.Height == y.Height && x.Width == y.Width;
    }

    public static bool HaveSameDimensions<T>(ReadOnlySpan2D<T> x, ReadOnlySpan2D<T> y, ReadOnlySpan2D<T> z)
    {
        return x.Height == y.Height && x.Width == y.Width
            && x.Height == z.Height && x.Width == z.Width;
    }

    public static void EnsureSameDimensions<T>(ReadOnlySpan2D<T> x, ReadOnlySpan2D<T> y)
    {
        if (!HaveSameDimensions(x, y))
        {
            ThrowHelper.ThrowArgumentException("Span2Ds must have the same dimensions.");
        }
    }

    public static void EnsureSameDimensions<T>(ReadOnlySpan2D<T> x, ReadOnlySpan2D<T> y, Span2D<T> z)
    {
        if (!HaveSameDimensions(x, y, z))
        {
            ThrowHelper.ThrowArgumentException("Span2Ds must have the same dimensions.");
        }
    }
}
