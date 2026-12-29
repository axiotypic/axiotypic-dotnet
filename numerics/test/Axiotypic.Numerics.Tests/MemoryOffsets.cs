// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;

namespace Axiotypic.Numerics;

/// <summary>Runs a kernel at each offset from a 64-byte boundary, the size of the widest hardware vector.</summary>
internal static class MemoryOffsets
{
    private const int Boundary = 64;

    /// <summary>Fails if the bits of the results depend on the offset of the arguments and results.</summary>
    /// <remarks>
    /// The bits can also change once because .NET recompiles the kernel. So after a difference, both offsets run again,
    /// and only a second difference counts.
    /// </remarks>
    public static void AssertSameBits<T>(Action<ReadOnlySpan<T>, Span<T>> kernel, T[] x, string description)
        where T : struct, IFloatingPointIeee754<T>
    {
        var perBoundary = Boundary / Marshal.SizeOf<T>();
        var stride = (x.Length + perBoundary) / perBoundary * perBoundary;

        // A pinned array keeps its address.
        var memory = GC.AllocateArray<T>(2 * (stride + perBoundary), pinned: true);
        var address = Marshal.UnsafeAddrOfPinnedArrayElement(memory, 0);
        var aligned = memory.AsSpan((int)((Boundary - (address % Boundary)) % Boundary / Marshal.SizeOf<T>()));
        long[]? expected = null;
        for (var offset = 0; offset < perBoundary; offset++)
        {
            var actual = Evaluate(kernel, x, aligned, stride, offset);
            expected ??= actual;
            if (!actual.AsSpan().SequenceEqual(expected))
            {
                expected = Evaluate(kernel, x, aligned, stride, 0);
                actual = Evaluate(kernel, x, aligned, stride, offset);
            }

            Assert.True(
                actual.AsSpan().SequenceEqual(expected),
                $"{typeof(T).Name}, length {x.Length}, {description}, offset {offset}.");
        }
    }

    private static long[] Evaluate<T>(
        Action<ReadOnlySpan<T>, Span<T>> kernel, T[] x, Span<T> aligned, int stride, int offset)
        where T : struct, IFloatingPointIeee754<T>
    {
        var input = aligned.Slice(offset, x.Length);
        var output = aligned.Slice(offset + stride, x.Length);
        x.CopyTo(input);
        kernel(input, output);

        // The bits of NaN and the sign of zero count too.
        return Array.ConvertAll(output.ToArray(), Bits);
    }

    // A conversion to another type can change the bits of NaN, so read those of the type itself.
    private static long Bits<T>(T value) =>
        value switch
        {
            double number => BitConverter.DoubleToInt64Bits(number),
            float number => BitConverter.SingleToInt32Bits(number),
            Half number => BitConverter.HalfToInt16Bits(number),
            _ => throw new NotSupportedException($"{typeof(T)} is not supported."),
        };
}
