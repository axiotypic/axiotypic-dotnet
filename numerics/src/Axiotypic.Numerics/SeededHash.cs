// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace Axiotypic.Numerics;

/// <summary>Hashes 128 bits with random keys that are chosen once for each process.</summary>
internal static class SeededHash
{
    private static readonly ulong s_key0 = CreateKey();
    private static readonly ulong s_key1 = CreateKey();
    private static readonly ulong s_key2 = CreateKey();
    private static readonly ulong s_key3 = CreateKey();
    private static readonly ulong s_key4 = CreateKey();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Compute(UInt128 bits)
    {
        // HashCode has a random seed too, but values can be chosen that share a hash whatever the seed is. Here, for any
        // two different values, the chance that random keys give both the same high half is 1 in 2^32. See Lemire and
        // Kaser, "Strongly universal string hashing is fast" (2014).
        var low = (ulong)bits;
        var high = (ulong)(bits >> 64);
        var sum = s_key0 + s_key1 * (uint)low + s_key2 * (low >> 32) + s_key3 * (uint)high + s_key4 * (high >> 32);

        // Evenly spaced values still have evenly spaced hashes, which can crowd into a few buckets of a table. The last
        // step of MurmurHash3 scatters them, and keeps different hashes different.
        var hash = (uint)(sum >> 32);
        hash = (hash ^ (hash >> 16)) * 0x85EBCA6B;
        hash = (hash ^ (hash >> 13)) * 0xC2B2AE35;
        return (int)(hash ^ (hash >> 16));
    }

    /// <summary>Gets bits that are the same for equal decimals and different for any others.</summary>
    public static UInt128 GetBits(decimal number)
    {
        if (number == 0)
        {
            return 0;
        }

        Span<int> parts = stackalloc int[4];
        _ = decimal.GetBits(number, parts);

        // Equal decimals can differ in trailing zeros. Only a multiple of ten has any, and it is even. 2^32 is one more
        // than a multiple of five, so the digits are a multiple of five only if their three parts add up to one.
        if (number.Scale > 0 && (parts[0] & 1) == 0
            && ((ulong)(uint)parts[0] + (uint)parts[1] + (uint)parts[2]) % 5 == 0)
        {
            // Dividing by one with 28 decimal places removes them.
            _ = decimal.GetBits(number / 1.0000000000000000000000000000m, parts);
        }

        return new UInt128(
            ((ulong)(uint)parts[3] << 32) | (uint)parts[2],
            ((ulong)(uint)parts[1] << 32) | (uint)parts[0]);
    }

    private static ulong CreateKey()
    {
        Span<byte> bytes = stackalloc byte[sizeof(ulong)];
        RandomNumberGenerator.Fill(bytes);
        return BitConverter.ToUInt64(bytes);
    }
}
