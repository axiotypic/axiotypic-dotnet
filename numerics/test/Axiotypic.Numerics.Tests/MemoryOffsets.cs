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
            var input = aligned.Slice(offset, x.Length);
            var output = aligned.Slice(offset + stride, x.Length);
            x.CopyTo(input);
            kernel(input, output);

            // The bits of NaN and the sign of zero count too.
            var actual = Array.ConvertAll(
                output.ToArray(), v => BitConverter.DoubleToInt64Bits(double.CreateTruncating(v)));
            expected ??= actual;
            Assert.True(
                actual.AsSpan().SequenceEqual(expected),
                $"{typeof(T).Name}, length {x.Length}, {description}, offset {offset}.");
        }
    }
}
