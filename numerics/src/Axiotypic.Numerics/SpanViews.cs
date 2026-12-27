// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Axiotypic.Numerics;

/// <summary>
/// Checks for shared storage and views a span as another number type with the same layout.
/// A generic caller can use the type it has tested for, or the single field of a sequential wrapper
/// such as <see cref="NaInt{T}"/> or <see cref="NaFloat{T}"/>.
/// </summary>
internal static class SpanViews
{
    // Asking Overlaps for an element offset throws if the shared bytes start partway through an element.
    // Only a common start and element type permit an in-place operation.
    internal static bool OverlapsAtOffset<T, TResult>(ReadOnlySpan<T> input, ReadOnlySpan<TResult> destination)
        where T : struct
        where TResult : struct
    {
        if (typeof(T) == typeof(TResult))
        {
            var values = As<T, TResult>(input);
            return values.Overlaps(destination) && !Unsafe.AreSame(in values[0], in destination[0]);
        }

        return Overlaps(input, destination);
    }

    /// <summary>Checks for shared bytes, even when the elements have different sizes.</summary>
    internal static bool Overlaps<T, TResult>(ReadOnlySpan<T> input, ReadOnlySpan<TResult> destination)
    {
        return !input.IsEmpty && !destination.IsEmpty
            && CompareStorage(in input[0], in destination[0], input.Length, destination.Length) == 0;
    }

    // For two nonempty ranges, return zero if they overlap, otherwise their order in the same buffer.
    // A collection can reorder separate arrays between two address comparisons. Use one byte offset
    // for both bounds, as Span.Overlaps does. The order of disjoint buffers is immaterial.
    internal static int CompareStorage<T, U>(in T left, in U right, int leftCount = 1, int rightCount = 1)
    {
        // SAFETY: The byte references are used only to compute the offset, never to access the data.
        unsafe
        {
            ref var first = ref Unsafe.As<T, byte>(ref Unsafe.AsRef(in left));
            ref var second = ref Unsafe.As<U, byte>(ref Unsafe.AsRef(in right));
            var offset = Unsafe.ByteOffset(in first, in second);
            if (unchecked((nuint)offset) < (nuint)leftCount * (nuint)Unsafe.SizeOf<T>()
                || unchecked((nuint)(-offset)) < (nuint)rightCount * (nuint)Unsafe.SizeOf<U>())
            {
                return 0;
            }

            return offset > 0 ? -1 : 1;
        }
    }

    /// <summary>Views a span for reading.</summary>
    /// <exception cref="InvalidOperationException">The types differ in size, or one holds a reference.</exception>
    public static ReadOnlySpan<TTo> As<TFrom, TTo>(ReadOnlySpan<TFrom> span)
        where TTo : struct
    {
        ThrowIfLayoutDiffers<TFrom, TTo>();
        // SAFETY: neither type holds a reference and the two have the same size, so the view covers the same memory. It
        // keeps the span's bounds and lifetime. Every bit pattern is a valid number.
        unsafe
        {
            return MemoryMarshal.CreateReadOnlySpan(
                ref Unsafe.As<TFrom, TTo>(ref MemoryMarshal.GetReference(span)), span.Length);
        }
    }

    /// <summary>Views a span for writing.</summary>
    /// <exception cref="InvalidOperationException">The types differ in size, or one holds a reference.</exception>
    public static Span<TTo> As<TFrom, TTo>(Span<TFrom> span)
        where TTo : struct
    {
        ThrowIfLayoutDiffers<TFrom, TTo>();
        // SAFETY: as above.
        unsafe
        {
            return MemoryMarshal.CreateSpan(
                ref Unsafe.As<TFrom, TTo>(ref MemoryMarshal.GetReference(span)), span.Length);
        }
    }

    // The answer is a constant for each pair of types, so compiled code does not test it again.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ThrowIfLayoutDiffers<TFrom, TTo>()
    {
        if (Unsafe.SizeOf<TFrom>() != Unsafe.SizeOf<TTo>()
            || RuntimeHelpers.IsReferenceOrContainsReferences<TFrom>()
            || RuntimeHelpers.IsReferenceOrContainsReferences<TTo>())
        {
            throw new InvalidOperationException($"{typeof(TFrom)} does not have the layout of {typeof(TTo)}.");
        }
    }
}
