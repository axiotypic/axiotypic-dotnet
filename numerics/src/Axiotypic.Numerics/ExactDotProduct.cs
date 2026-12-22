// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Numerics;

namespace Axiotypic.Numerics;

// Exact reductions for columns of finite doubles. Accumulate into fixed-size
// bins so the cost of constructing BigIntegers is independent of row count.
internal static class ExactDotProduct
{
    internal static ExactProductSum Sum(ReadOnlySpan<double> column, CancellationToken cancellationToken) =>
        Compute(column, default, cancellationToken);

    internal static ExactProductSum Compute(ReadOnlySpan<double> left, ReadOnlySpan<double> right,
        CancellationToken cancellationToken)
    {
        // Each significand is multiplied by 2^(e-1074), with e in [0, 2045].
        // A bin covers 16 successive exponents. The largest bin index for a
        // product is floor(4090/16), plus four bins for the high 64 bits.
        Span<Int128> bins = stackalloc Int128[260];
        bins.Clear();
        var first = bins.Length;
        var last = -1;
        for (var i = 0; i < left.Length; i++)
        {
            if ((i & 1023) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var x = left[i];
            var y = right.IsEmpty ? 1 : right[i];
            if (x == 0 || y == 0)
            {
                continue;
            }

            var a = Decode(x, out var ex);
            var b = Decode(y, out var ey);
            var exponent = ex + ey;
            var index = exponent >> 4;

            // A shifted product needs at most 106 + 15 bits plus its sign.
            // Splitting at 64 bits leaves room for up to int.MaxValue terms
            // per dot product, including bins receiving both halves.
            var product = Math.BigMul(a, b) << (exponent & 15);
            bins[index] += unchecked((ulong)product);
            bins[index + 4] += product >> 64;
            first = Math.Min(first, index);
            last = Math.Max(last, index + 4);
        }

        if (last < first)
        {
            return default;
        }

        // Propagate the signed carry in base 2¹⁶. Keep all bits of the top
        // bin so the two's complement representation has the correct sign.
        Span<byte> bytes = stackalloc byte[(last - first) * 2 + 16];
        Int128 carry = 0;
        for (var i = first; i < last; i++)
        {
            carry += bins[i];
            BinaryPrimitives.WriteUInt16LittleEndian(bytes[((i - first) * 2)..], unchecked((ushort)carry));
            carry >>= 16;
        }

        BinaryPrimitives.WriteInt128LittleEndian(bytes[^16..], carry + bins[last]);
        return ExactProductSum.FromFixedPoint(new BigInteger(bytes), 2148 - 16 * first);
    }

    private static long Decode(double value, out int exponent)
    {
        const long hiddenBit = 1L << 52;
        var bits = BitConverter.DoubleToInt64Bits(value);
        var field = (int)(bits >> 52) & 0x7ff;
        exponent = Math.Max(0, field - 1);
        var significand = (bits & (hiddenBit - 1)) | (field == 0 ? 0 : hiddenBit);
        return bits < 0 ? -significand : significand;
    }
}
