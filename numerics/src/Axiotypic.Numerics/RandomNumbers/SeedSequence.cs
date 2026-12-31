// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Axiotypic.Numerics.RandomNumbers;

/// <summary>NumPy's four-word SeedSequence convention for a 128-bit integer and an optional child index.</summary>
internal static class SeedSequence
{
    internal static UInt128 NewSeed()
    {
        Span<byte> bytes = stackalloc byte[16];
        RandomNumberGenerator.Fill(bytes);
        return BinaryPrimitives.ReadUInt128LittleEndian(bytes);
    }

    internal static UInt128 FromInt32(int seed)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(seed);
        return (UInt128)seed;
    }

    // Melissa O'Neill's fixed-entropy seed sequence, with NumPy's constants for the output words. See
    // https://www.pcg-random.org/posts/developing-a-seed_seq-alternative.html. All word operations wrap modulo 2^32.
    // NumPy pads small integer seeds to four words before appending a spawn key.
    internal static void Expand(UInt128 seed, uint? stream, Span<ulong> destination)
    {
        Span<uint> pool = stackalloc uint[4];
        uint factor = 0x43b0d7e5;
        for (var i = 0; i < pool.Length; i++)
        {
            pool[i] = Scramble(unchecked((uint)seed), ref factor, 0x931e8875);
            seed >>= 32;
        }

        // Each word influences every other word. Read the updated pool at each step.
        for (var source = 0; source < pool.Length; source++)
        {
            for (var target = 0; target < pool.Length; target++)
            {
                if (source != target)
                {
                    Mix(ref pool[target], pool[source], ref factor);
                }
            }
        }

        if (stream is { } index)
        {
            foreach (ref var word in pool)
            {
                Mix(ref word, index, ref factor);
            }
        }

        factor = 0x8b51f9dd;
        for (var i = 0; i < destination.Length; i++)
        {
            var pair = 2 * (i % 2);
            var low = Scramble(pool[pair], ref factor, 0x58f38ded);
            var high = Scramble(pool[pair + 1], ref factor, 0x58f38ded);
            destination[i] = ((ulong)high << 32) | low;
        }
    }

    private static void Mix(ref uint target, uint source, ref uint factor)
    {
        var other = Scramble(source, ref factor, 0x931e8875);
        var value = unchecked((target * 0xca01f9dd) - (other * 0x4973f715));
        target = value ^ (value >> 16);
    }

    private static uint Scramble(uint value, ref uint factor, uint multiplier)
    {
        value ^= factor;
        factor = unchecked(factor * multiplier);
        value = unchecked(value * factor);
        return value ^ (value >> 16);
    }
}
