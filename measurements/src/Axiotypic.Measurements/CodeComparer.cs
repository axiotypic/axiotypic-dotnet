// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Measurements;

/// <summary>
/// Uses default equality and a seeded hash for numeric and date codes.
/// </summary>
/// <remarks>
/// The domain index serves both validation and projected counts. Many codes with the same default hash would
/// slow down both, including for in-memory types that version 1 catalogs cannot store.
/// </remarks>
internal sealed class CodeComparer<T> : IEqualityComparer<T> where T : notnull
{
    // The most codes that a lookup may have to compare because their default hashes were chosen to be the same.
    private const int MaxDefaultHashes = 100;

    private CodeComparer()
    {
    }

    /// <summary>Uses the default comparer for small codebooks, text, small integers and application types.</summary>
    public static IEqualityComparer<T>? ForCount(int count) => count > MaxDefaultHashes &&
        (typeof(T) == typeof(int) || typeof(T) == typeof(uint) || typeof(T) == typeof(long) || typeof(T) == typeof(ulong)
            || typeof(T) == typeof(Int128) || typeof(T) == typeof(UInt128)
            || typeof(T) == typeof(float) || typeof(T) == typeof(double) || typeof(T) == typeof(decimal)
            || typeof(T) == typeof(DateTime64) || typeof(T) == typeof(DateTime) || typeof(T) == typeof(DateTimeOffset))
            ? new CodeComparer<T>() : null;

    public bool Equals(T? x, T? y) => EqualityComparer<T>.Default.Equals(x, y);

    public int GetHashCode(T code) => SeededHash.Compute(code switch
    {
        long number => (ulong)number,
        ulong number => number,
        Int128 number => (UInt128)number,
        UInt128 number => number,
        // Default equality treats the two zeros as equal, and likewise all NaNs.
        double number => BitConverter.DoubleToUInt64Bits(double.IsNaN(number) ? double.NaN : number + 0.0),
        decimal number => SeededHash.GetBits(number),
        DateTime64 date => (ulong)date.TotalMilliseconds,
        DateTime date => (ulong)date.Ticks,
        DateTimeOffset date => (ulong)date.UtcTicks,
        _ => (uint)code.GetHashCode(),
    });
}
