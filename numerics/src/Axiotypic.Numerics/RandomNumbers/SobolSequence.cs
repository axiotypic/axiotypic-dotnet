// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics.RandomNumbers;

/// <summary>Generates unscrambled Sobol points in [0, 1) in each coordinate, in Gray code order.</summary>
/// <remarks>
/// Point zero is the origin. Each coordinate is an exact multiple of 2⁻⁵³. Directions use Joe and Kuo's
/// <c>new-joe-kuo-6.21201</c> table. Use an instance on one thread at a time. The points are deterministic
/// and successive points are dependent.
/// </remarks>
public sealed partial class SobolSequence
{
    private const int Bits = 53;

    private const int DirectionCount = 64;

    /// <summary>The number of points in the 53-bit sequence, including the origin.</summary>
    public const long PointCount = 1L << Bits;

    private static readonly long[] s_directions = CreateDirections();
    private readonly long[] _point;

    /// <summary>Starts at the given zero-based point without generating earlier points.</summary>
    /// <param name="dimension">The number of coordinates per point, from 1 through <see cref="MaxDimension"/>.</param>
    /// <param name="startIndex">The first point to return. Defaults to zero.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The dimension is unsupported or <paramref name="startIndex"/> is outside [0, <see cref="PointCount"/>).
    /// </exception>
    public SobolSequence(int dimension, long startIndex = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dimension);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(dimension, MaxDimension);
        ArgumentOutOfRangeException.ThrowIfNegative(startIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(startIndex, PointCount);

        _point = new long[dimension];
        NextIndex = startIndex;

        // Joe and Kuo, equations (4) and (5), https://web.maths.unsw.edu.au/~fkuo/sobol/joe-kuo-notes.pdf.
        // Each set bit of the Gray code contributes one direction to the point.
        for (var gray = startIndex ^ (startIndex >> 1); gray != 0; gray &= gray - 1)
        {
            ToggleDirection(BitOperations.TrailingZeroCount(gray));
        }
    }

    /// <summary>Gets the number of coordinates per point.</summary>
    public int Dimension => _point.Length;

    /// <summary>Gets the largest number of coordinates supported by the included direction numbers.</summary>
    public static int MaxDimension => DirectionCount;

    /// <summary>Gets the zero-based index of the next point, or null after the last point.</summary>
    public long? NextIndex { get; private set; }

    /// <summary>Fills the caller's span with consecutive points and advances by the number of rows written.</summary>
    /// <param name="destination">
    /// Row-major storage with <see cref="Dimension"/> coordinates per row. An empty span advances by zero.
    /// </param>
    /// <exception cref="NumericsArgumentException">The span does not hold a whole number of rows.</exception>
    /// <exception cref="InvalidOperationException">Too few points remain to fill the span.</exception>
    public void Fill(Span<double> destination) => FillCore(destination, block: false);

    /// <summary>Fills the caller's span with one aligned block of 2^m points and advances past it.</summary>
    /// <remarks>
    /// Start at a multiple of the row count, including zero. Each coordinate then visits every one of
    /// the 2^m equal half-open intervals in [0, 1) exactly once. Use <see cref="Fill"/> for arbitrary batches.
    /// </remarks>
    /// <param name="destination">
    /// Row-major storage with <see cref="Dimension"/> coordinates per row and a power of two rows.
    /// </param>
    /// <exception cref="NumericsArgumentException">The span does not hold a power of two complete rows.</exception>
    /// <exception cref="InvalidOperationException">
    /// <see cref="NextIndex"/> is not a multiple of the row count or too few points remain.
    /// </exception>
    public void FillBlock(Span<double> destination) => FillCore(destination, block: true);

    private void FillCore(Span<double> destination, bool block)
    {
        var count = destination.Length / Dimension;
        if (destination.Length % Dimension != 0)
        {
            throw new NumericsArgumentException("Supply a whole number of points.", nameof(destination));
        }

        if (block && !BitOperations.IsPow2(count))
        {
            throw new NumericsArgumentException("A block must contain a power of two points.", nameof(destination));
        }

        if (count == 0)
        {
            return;
        }

        if (NextIndex is not { } next || count > PointCount - next)
        {
            throw new InvalidOperationException("Too few Sobol points remain to fill the destination.");
        }

        if (block && next % count != 0)
        {
            throw new InvalidOperationException("A Sobol block must start at a multiple of its point count.");
        }

        for (var offset = 0; offset < destination.Length; offset += Dimension)
        {
            for (var column = 0; column < Dimension; column++)
            {
                destination[offset + column] = _point[column] * (1.0 / PointCount);
            }

            // Consecutive Gray codes differ at the lowest set bit of the new index.
            next++;
            if (next < PointCount)
            {
                ToggleDirection(BitOperations.TrailingZeroCount(next));
            }
        }

        NextIndex = next == PointCount ? null : next;
    }

    private void ToggleDirection(int bit)
    {
        var offset = bit * MaxDimension;
        for (var column = 0; column < Dimension; column++)
        {
            _point[column] ^= s_directions[offset + column];
        }
    }
}
