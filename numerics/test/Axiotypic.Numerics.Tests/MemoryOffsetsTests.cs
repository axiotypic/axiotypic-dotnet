// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Xunit.Sdk;

namespace Axiotypic.Numerics;

public sealed class MemoryOffsetsTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    public void AKernelThatDependsOnTheAddressFails(int length)
    {
        // Only one offset of the eight for double is special, as when one element more shares a vector.
        for (var offset = 0; offset < 64; offset += sizeof(double))
        {
            var special = (nuint)offset;
            _ = Assert.ThrowsAny<XunitException>(() => MemoryOffsets.AssertSameBits<double>(
                (x, destination) => destination.Fill(Offset(x) == special ? 1 : 0),
                new double[length],
                "one offset differs"));
        }

        static nuint Offset(ReadOnlySpan<double> x)
        {
            // SAFETY: The address is only a number here, and nothing reads or writes through it.
            unsafe
            {
                return (nuint)Unsafe.AsPointer(ref MemoryMarshal.GetReference(x)) % 64;
            }
        }
    }

    // As when .NET recompiles the kernel between two calls, or during one.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(7)]
    public void AKernelThatChangesOncePasses(int call)
    {
        var calls = 0;
        MemoryOffsets.AssertSameBits<double>(
            (x, destination) =>
            {
                destination.Fill(calls < call ? 0 : 1);
                destination[0] = calls <= call ? 0 : 1;
                calls++;
            },
            new double[3],
            "a change");
    }
}
