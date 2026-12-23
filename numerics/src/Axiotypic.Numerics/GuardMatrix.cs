// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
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
        if (Overlaps(input, destination, index))
        {
            throw new NumericsArgumentException("The output must not overlap an input.", nameof(destination));
        }
    }

    // Whether any logical element of the input shares storage with the destination.
    // The index workspace has one element per input dimension.
    public static bool Overlaps<T>(in ReadOnlyTensorSpan<T> input, ReadOnlySpan<double> destination, Span<nint> index)
        where T : struct
    {
        if (destination.IsEmpty || input.IsEmpty || RuntimeHelpers.IsReferenceOrContainsReferences<T>())
        {
            return false;
        }

        // Strides are never negative, so the first and last elements bound the addresses. Only a
        // shared range needs a full traversal to distinguish the logical elements from padding.
        index.Clear();
        if (MatrixOutput.Before(in destination[^1], in input[index]))
        {
            return false;
        }

        for (var i = 0; i < index.Length; i++)
        {
            index[i] = input.Lengths[i] - 1;
        }

        if (MatrixOutput.Before(in input[index], in destination[0]))
        {
            return false;
        }

        index.Clear();
        do
        {
            ref readonly var element = ref input[index];
            if (!MatrixOutput.Before(in element, in destination[0])
                && !MatrixOutput.Before(in destination[^1], in element))
            {
                return true;
            }
        }
        while (TensorViews.Advance(index, input.Lengths));

        return false;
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
