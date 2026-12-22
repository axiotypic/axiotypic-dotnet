// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
        // The hash of text takes a random key. HashCode has a random seed too, but values can be
        // chosen that share a hash whatever its seed is.
        var bits = GetBits(value);

        // SAFETY: both types are unmanaged, and any two bytes are a valid char. The view does not outlive bits.
        unsafe
        {
            return string.GetHashCode(
                MemoryMarshal.Cast<UInt128, char>(new ReadOnlySpan<UInt128>(in bits)), StringComparison.Ordinal);
        }
    }

    // Equal values must give equal bits. Unequal values of a type that JSON supports give unequal bits.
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
            DateTime64 date => (ulong)date.TotalMilliseconds,
            DateTime date => (ulong)date.Ticks,
            DateTimeOffset date => (ulong)date.UtcTicks,
            NaInt<long> number => (ulong)(long)number,
            NaInt<ulong> number => (ulong)number,
            NaFloat<double> number => GetBits((double)number),
            NaInt<DateTime64> date => (ulong)((DateTime64)date).TotalMilliseconds,
            NaValue<DateTime> date => (ulong)((DateTime)date).Ticks,
            NaValue<DateTimeOffset> date => (ulong)((DateTimeOffset)date).UtcTicks,

            // The default hash of a type of up to 32 bits keeps them all. Any other type has only its own hash.
            _ => (uint)value.GetHashCode(),
        };
    }

    private static UInt128 GetBits(double number)
    {
        // Adding zero turns -0 into 0.
        return BitConverter.DoubleToUInt64Bits(number + 0.0);
    }

    private static UInt128 GetBits(decimal number)
    {
        if (number == 0)
        {
            return 0;
        }

        // Dividing by one with 28 decimal places removes trailing zeros.
        Span<int> parts = stackalloc int[4];
        _ = decimal.GetBits(number / 1.0000000000000000000000000000m, parts);
        return new UInt128(
            ((ulong)(uint)parts[3] << 32) | (uint)parts[2],
            ((ulong)(uint)parts[1] << 32) | (uint)parts[0]);
    }
}
