// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Axiotypic.Numerics;

/// <summary>
/// Views a span as one of another number type with the same layout: the type itself, where a generic caller has tested
/// for it, or the type that <see cref="NaInt{T}"/> or <see cref="NaFloat{T}"/> wraps. Each wrapper is a sequential
/// struct with one field.
/// </summary>
internal static class SpanViews
{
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
