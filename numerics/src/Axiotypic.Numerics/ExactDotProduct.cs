// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Numerics;

namespace Axiotypic.Numerics;

// Exact reductions for columns of finite doubles. Accumulate into fixed-size
// bins so the cost of constructing BigIntegers is independent of row count.
internal static class ExactDotProduct
{
    // Each significand is multiplied by 2^(e-1074), with e in [0, 2045].
    // A bin covers 16 successive exponents. The largest bin index for a
    // product is floor(4090/16), plus four bins for the high 64 bits.
    private const int BinCount = 260;

    internal static ExactProductSum Sum(ReadOnlySpan<double> column, CancellationToken cancellationToken)
    {
        const int size = 256;
        Span<long> significands = stackalloc long[size];
        Span<short> exponents = stackalloc short[size];
        Span<long> ones = stackalloc long[size];
        Span<short> oneExponents = stackalloc short[size];
        ones.Fill(Split(1, out var one));
        oneExponents.Fill(one);
        var bins = new Bins(stackalloc Int128[BinCount]);
        for (var i = 0; i < column.Length; i += size)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(size, column.Length - i);
            Split(column.Slice(i, count), significands, exponents);
            bins.Add(significands[..count], exponents, ones, oneExponents);
        }

        return bins.Total();
    }

    // For a single pair. Use ExactColumns when each column is multiplied by many others.
    internal static ExactProductSum Compute(ReadOnlySpan<double> left, ReadOnlySpan<double> right)
    {
        var size = Math.Min(256, left.Length);
        Span<long> leftSignificands = stackalloc long[size];
        Span<short> leftExponents = stackalloc short[size];
        Span<long> rightSignificands = stackalloc long[size];
        Span<short> rightExponents = stackalloc short[size];
        var bins = new Bins(stackalloc Int128[BinCount]);
        for (var i = 0; i < left.Length; i += size)
        {
            var count = Math.Min(size, left.Length - i);
            Split(left.Slice(i, count), leftSignificands, leftExponents);
            Split(right.Slice(i, count), rightSignificands, rightExponents);
            bins.Add(leftSignificands[..count], leftExponents, rightSignificands, rightExponents);
        }

        return bins.Total();
    }

    // The columns hold the parts that Split gives.
    internal static ExactProductSum Compute(ReadOnlySpan<long> left, ReadOnlySpan<short> leftExponents,
        ReadOnlySpan<long> right, ReadOnlySpan<short> rightExponents, CancellationToken cancellationToken)
    {
        const int size = 1024;
        var bins = new Bins(stackalloc Int128[BinCount]);
        for (var i = 0; i < left.Length; i += size)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bins.Add(left.Slice(i, Math.Min(size, left.Length - i)), leftExponents[i..], right[i..], rightExponents[i..]);
        }

        return bins.Total();
    }

    private ref struct Bins
    {
        private readonly Span<Int128> _bins;
        private int _first = BinCount;
        private int _last = -1;

        internal Bins(Span<Int128> bins)
        {
            bins.Clear();
            _bins = bins;
        }

        internal void Add(ReadOnlySpan<long> left, ReadOnlySpan<short> leftExponents, ReadOnlySpan<long> right,
            ReadOnlySpan<short> rightExponents)
        {
            leftExponents = leftExponents[..left.Length];
            right = right[..left.Length];
            rightExponents = rightExponents[..left.Length];
            var first = _first;
            var last = _last;
            for (var i = 0; i < left.Length; i++)
            {
                if (left[i] == 0 || right[i] == 0)
                {
                    continue;
                }

                var exponent = leftExponents[i] + rightExponents[i];
                var index = exponent >> 4;

                // A shifted product needs at most 106 + 15 bits plus its sign.
                // Splitting at 64 bits leaves room for up to int.MaxValue terms
                // per dot product, including bins receiving both halves.
                var product = Math.BigMul(left[i], right[i]) << (exponent & 15);
                _bins[index] += unchecked((ulong)product);
                _bins[index + 4] += product >> 64;
                first = Math.Min(first, index);
                last = Math.Max(last, index + 4);
            }

            (_first, _last) = (first, last);
        }

        internal readonly ExactProductSum Total()
        {
            if (_last < _first)
            {
                return default;
            }

            // Propagate the signed carry in base 2¹⁶. Keep all bits of the top
            // bin so the two's complement representation has the correct sign.
            Span<byte> bytes = stackalloc byte[(_last - _first) * 2 + 16];
            Int128 carry = 0;
            for (var i = _first; i < _last; i++)
            {
                carry += _bins[i];
                BinaryPrimitives.WriteUInt16LittleEndian(bytes[((i - _first) * 2)..], unchecked((ushort)carry));
                carry >>= 16;
            }

            BinaryPrimitives.WriteInt128LittleEndian(bytes[^16..], carry + _bins[_last]);
            return ExactProductSum.FromFixedPoint(new BigInteger(bytes), 2148 - 16 * _first);
        }
    }

    internal static void Split(ReadOnlySpan<double> values, Span<long> significands, Span<short> exponents)
    {
        for (var i = 0; i < values.Length; i++)
        {
            significands[i] = Split(values[i], out exponents[i]);
        }
    }

    private static long Split(double value, out short exponent)
    {
        const long hiddenBit = 1L << 52;
        var bits = BitConverter.DoubleToInt64Bits(value);
        var field = (int)(bits >> 52) & 0x7ff;
        exponent = (short)Math.Max(0, field - 1);
        var significand = (bits & (hiddenBit - 1)) | (field == 0 ? 0 : hiddenBit);
        return bits < 0 ? -significand : significand;
    }
}
