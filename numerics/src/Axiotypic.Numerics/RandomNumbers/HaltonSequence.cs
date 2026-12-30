// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.RandomNumbers;

/// <summary>Generates successive points of the unscrambled Halton sequence in the unit cube.</summary>
/// <remarks>
/// Point zero is the origin. Coordinate zero uses base 2, coordinate one uses base 3 and so on through the primes.
/// Each coordinate reverses the digits of the point index after the radix point. It rounds to the nearest
/// <see cref="double"/> (ties to even), replacing a rounded 1 with the largest value below 1.
/// Distinct coordinates can round to the same value. In higher dimensions, pairs of coordinates can form stripes.
/// Use each instance on one thread at a time.
/// </remarks>
public sealed class HaltonSequence
{
    private static ReadOnlySpan<uint> Bases =>
    [
        2, 3, 5, 7, 11, 13, 17, 19, 23, 29, 31, 37, 41, 43, 47, 53,
        59, 61, 67, 71, 73, 79, 83, 89, 97, 101, 103, 107, 109, 113, 127, 131,
        137, 139, 149, 151, 157, 163, 167, 173, 179, 181, 191, 193, 197, 199, 211, 223,
        227, 229, 233, 239, 241, 251, 257, 263, 269, 271, 277, 281, 283, 293, 307, 311,
    ];

    /// <summary>Starts a sequence at the given zero-based point index, which defaults to the origin.</summary>
    /// <param name="dimension">Number of coordinates per point, from 1 through <see cref="MaxDimension"/>.</param>
    /// <param name="startIndex">First point to generate, from 0 through <see cref="long.MaxValue"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The dimension or starting index is outside its range.</exception>
    public HaltonSequence(int dimension, long startIndex = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dimension);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(dimension, MaxDimension);
        ArgumentOutOfRangeException.ThrowIfNegative(startIndex);

        Dimension = dimension;
        NextIndex = startIndex;
    }

    /// <summary>Gets the largest supported dimension, 64.</summary>
    public static int MaxDimension => Bases.Length;

    /// <summary>Gets the number of coordinates per point.</summary>
    public int Dimension { get; }

    /// <summary>Gets the next point index, or null after the point at <see cref="long.MaxValue"/>.</summary>
    public long? NextIndex { get; private set; }

    /// <summary>Fills the span with consecutive points, one row per point, and advances by the number of rows.</summary>
    /// <param name="destination">
    /// A row-major buffer. Coordinate j of row i goes at offset i × <see cref="Dimension"/> + j, counting from zero.
    /// An empty span leaves the sequence unchanged. The sequence does not retain the buffer.
    /// </param>
    /// <exception cref="NumericsArgumentException">The buffer length is not a multiple of the dimension.</exception>
    /// <exception cref="InvalidOperationException">The sequence has fewer points left than requested.</exception>
    public void Fill(Span<double> destination)
    {
        if (destination.IsEmpty)
        {
            return;
        }

        var (count, remainder) = int.DivRem(destination.Length, Dimension);
        if (remainder != 0)
        {
            throw new NumericsArgumentException("The buffer must hold whole points.", nameof(destination));
        }

        if (NextIndex is not { } start || count - 1 > long.MaxValue - start)
        {
            throw new InvalidOperationException("The batch would pass the last Halton point.");
        }

        var bases = Bases[..Dimension];
        for (var i = 0; i < count; i++)
        {
            var index = (ulong)(start + i);
            for (var j = 0; j < bases.Length; j++)
            {
                destination[(i * Dimension) + j] = RadicalInverse(index, bases[j]);
            }
        }

        var last = start + (count - 1);
        NextIndex = last == long.MaxValue ? null : last + 1;
    }

    // Halton (1960), https://doi.org/10.1007/BF01386213. Keep the reversed digits as an exact fraction.
    private static double RadicalInverse(ulong index, uint radix)
    {
        UInt128 numerator = 0;
        UInt128 denominator = 1;
        while (index != 0)
        {
            var (quotient, digit) = ulong.DivRem(index, radix);
            numerator = (numerator * radix) + digit;
            denominator *= radix;
            index = quotient;
        }

        if (denominator <= 1UL << 53)
        {
            return (double)(ulong)numerator / (ulong)denominator;
        }

        // Scale the fraction to a 53-bit significand. The denominator is at most 311 times the
        // original index, so it uses at most 72 bits and the shifted numerator fits in 125 bits.
        var shift = (int)(UInt128.Log2(denominator) - UInt128.Log2(numerator));
        if ((numerator << shift) < denominator)
        {
            shift++;
        }

        shift += 52;
        var (significand, remainder) = UInt128.DivRem(numerator << shift, denominator);
        var twice = remainder << 1;
        if (twice > denominator || (twice == denominator && UInt128.IsOddInteger(significand)))
        {
            significand++;
        }

        return Math.Min(double.ScaleB((double)(ulong)significand, -shift), double.BitDecrement(1));
    }
}
