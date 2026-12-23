// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Axiotypic.Numerics;

/// <summary>
/// Treats values as equal when the default comparer does, but gives them hash codes that a document's
/// author cannot predict.
/// </summary>
/// <remarks>
/// The default hash of a number or a date is public and folds all but 32 bits away. A document can
/// therefore list many distinct values that share one hash, and every lookup would search them all.
/// </remarks>
internal sealed class SeededEqualityComparer<T> : IEqualityComparer<T>
    where T : IEquatable<T>
{
    private SeededEqualityComparer()
    {
    }

    /// <summary>
    /// Gets the comparer, or <see langword="null"/> for text, whose default hash is already seeded.
    /// </summary>
    public static IEqualityComparer<T>? Instance { get; } =
        typeof(T) == typeof(string) || typeof(T) == typeof(NaValue<string>) ? null : new SeededEqualityComparer<T>();

    public bool Equals(T? x, T? y)
    {
        return EqualityComparer<T>.Default.Equals(x, y);
    }

    public int GetHashCode(T value)
    {
        return SeededHash.Compute(GetBits(value));
    }

    // Equal values must give equal bits. Unequal values of a type listed here give unequal bits, except that -1 and NA
    // give the same ones in NaInt<Int128>.
    // Only one case remains for each type, but the compiler counts them all when it decides whether to inline.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static UInt128 GetBits(T value)
    {
        // Every NaN equals every other, and so does every NA.
        if (MissingValue<T>.Is(value))
        {
            return UInt128.MaxValue;
        }

        return value switch
        {
            long number => (ulong)number,
            ulong number => number,
            double number => GetBits(number),
            decimal number => GetBits(number),
            Int128 number => (UInt128)number,
            UInt128 number => number,
            DateTime64 date => (ulong)date.TotalMilliseconds,
            DateTime date => (ulong)date.Ticks,
            DateTimeOffset date => (ulong)date.UtcTicks,
            nint number => (ulong)number,
            nuint number => number,
            NFloat number => GetBits((double)number),
            TimeSpan time => (ulong)time.Ticks,
            TimeOnly time => (ulong)time.Ticks,
            Guid id => GetBits(id),
            NaInt<long> number => (ulong)(long)number,
            NaInt<ulong> number => (ulong)number,
            NaInt<Int128> number => (UInt128)(Int128)number,
            NaInt<UInt128> number => (UInt128)number,
            NaFloat<double> number => GetBits((double)number),
            NaInt<DateTime64> date => (ulong)((DateTime64)date).TotalMilliseconds,
            NaValue<DateTime> date => (ulong)((DateTime)date).Ticks,
            NaValue<DateTimeOffset> date => (ulong)((DateTimeOffset)date).UtcTicks,
            NaInt<nint> number => (ulong)(nint)number,
            NaInt<nuint> number => (nuint)number,
            NaFloat<NFloat> number => GetBits((double)(NFloat)number),
            NaValue<decimal> number => GetBits((decimal)number),
            NaValue<TimeSpan> time => (ulong)((TimeSpan)time).Ticks,
            NaValue<TimeOnly> time => (ulong)((TimeOnly)time).Ticks,
            NaValue<Guid> id => GetBits((Guid)id),

            // The default hash of a type of up to 32 bits keeps them all. Any other type has only its own hash.
            _ => (uint)value.GetHashCode(),
        };
    }

    private static UInt128 GetBits(double number)
    {
        // Adding zero turns -0 into 0.
        return BitConverter.DoubleToUInt64Bits(number + 0.0);
    }

    private static UInt128 GetBits(Guid id)
    {
        Span<byte> bytes = stackalloc byte[16];
        _ = id.TryWriteBytes(bytes);
        return BinaryPrimitives.ReadUInt128LittleEndian(bytes);
    }

    private static UInt128 GetBits(decimal number)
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
}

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

    private static ulong CreateKey()
    {
        Span<byte> bytes = stackalloc byte[sizeof(ulong)];
        RandomNumberGenerator.Fill(bytes);
        return BitConverter.ToUInt64(bytes);
    }
}
