// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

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
            decimal number => SeededHash.GetBits(number),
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
            NaValue<decimal> number => SeededHash.GetBits((decimal)number),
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
}
