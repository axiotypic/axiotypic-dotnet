// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Axiotypic.Numerics;

/// <summary>
/// <see cref="TensorPrimitives"/> calls that take sines, cosines and tangents, with results that do not depend on the
/// address of the data.
/// </summary>
/// <remarks>
/// <para>
/// TensorPrimitives chooses one method for all the elements of a hardware vector, and the methods round differently. The
/// address of the data decides which elements share a vector. These are the limits in version 11:
/// </para>
/// <list type="bullet">
/// <item>For a sine or cosine, the largest magnitude decides between a method for tiny values, one for values below π/4,
/// one for values below 5,000,000, and the scalar function.</item>
/// <item>For a tangent, the scalar function takes over beyond 8,388,608 for <see cref="double"/> and 1,048,576 for
/// <see cref="float"/>. Without fused multiply-add, it also does so near a multiple of π/2.</item>
/// <item>NaN and the infinities always need the scalar function. <see cref="Half"/> is calculated in
/// <see cref="float"/>.</item>
/// </list>
/// <para>
/// Ordinary values are on both sides of these limits, so it is not enough to take extreme values out. These kernels
/// calculate in a buffer that starts at a 64-byte boundary. The same elements then always share a vector, whatever the
/// limits are. An element's last bits can still depend on the elements near it.
/// </para>
/// <para>
/// The last bits of a sine or cosine can also change while a process runs. The precompiled code of .NET takes a wide
/// vector in halves, and each half chooses its own method. Once the runtime recompiles that code, the whole vector
/// shares one.
/// </para>
/// </remarks>
internal static class TrigonometricKernels
{
    // The size in bytes of the widest hardware vector, and so the largest alignment that TensorPrimitives looks for.
    private const int Alignment = 64;

    // The size of the buffer in bytes, without the space to align it.
    private const int BufferSize = 4096;

    /// <summary>
    /// Writes the sine of each value. The destination may be the input, but must not overlap it in any other way.
    /// </summary>
    public static void Sin<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : struct, ITrigonometricFunctions<T> =>
        Evaluate(x, destination, PinnedPrimitives.Sin);

    /// <summary>
    /// Writes the cosine of each value. The destination may be the input, but must not overlap it in any other way.
    /// </summary>
    public static void Cos<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : struct, ITrigonometricFunctions<T> =>
        Evaluate(x, destination, PinnedPrimitives.Cos);

    /// <summary>
    /// Writes the tangent of each value. The destination may be the input, but must not overlap it in any other way.
    /// </summary>
    public static void Tan<T>(ReadOnlySpan<T> x, Span<T> destination)
        where T : struct, ITrigonometricFunctions<T> =>
        Evaluate(x, destination, PinnedPrimitives.Tan);

    private static void Evaluate<T>(
        ReadOnlySpan<T> x, Span<T> destination, Action<ReadOnlySpan<T>, Span<T>> kernel)
        where T : struct
    {
        // TensorPrimitives calculates any other type one element at a time.
        if (typeof(T) != typeof(double) && typeof(T) != typeof(float) && typeof(T) != typeof(Half))
        {
            kernel(x, destination);
            return;
        }

        // Refuse a short destination before writing to it.
        destination = destination[..x.Length];

        var capacity = Math.Min(x.Length, BufferSize / Unsafe.SizeOf<T>());
        Span<byte> memory = stackalloc byte[(capacity * Unsafe.SizeOf<T>()) + Alignment];
        var buffer = Align<T>(memory)[..capacity];
        while (!x.IsEmpty)
        {
            var length = Math.Min(x.Length, capacity);
            var values = buffer[..length];
            x[..length].CopyTo(values);
            kernel(values, values);
            values.CopyTo(destination);
            x = x[length..];
            destination = destination[length..];
        }
    }

    // Views the memory from its first 64-byte boundary on. The memory must be on the stack, because the garbage collector
    // can move anything else.
    private static Span<T> Align<T>(Span<byte> stack)
        where T : struct
    {
        // SAFETY: the address is only read, to find the boundary. The view keeps the span's bounds and lifetime, and it is
        // aligned for T. T is a floating-point type, which holds no reference and for which every bit pattern is valid.
        unsafe
        {
            var skipped = (int)(-(nint)Unsafe.AsPointer(ref MemoryMarshal.GetReference(stack)) & (Alignment - 1));
            return MemoryMarshal.Cast<byte, T>(stack[skipped..]);
        }
    }
}
