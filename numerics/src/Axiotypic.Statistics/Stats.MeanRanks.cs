// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Stats
{
    /// <summary>
    /// Writes the rank of each value, counting from one, with the mean rank for equal values. Returns
    /// <see langword="false"/> if a value is missing, because it has no rank.
    /// </summary>
    internal static bool TryGetMeanRanks<T>(ReadOnlySpan<T> span, Span<double> ranks)
        where T : struct, INumber<T>
    {
        return TryGetMeanRanks(span, ranks, out _);
    }

    /// <summary>
    /// Writes the rank of each value, counting from one, with the mean rank for equal values, and adds up the ties. Returns
    /// <see langword="false"/> if a value is missing, because it has no rank.
    /// </summary>
    /// <param name="span">The values, which stay in their order.</param>
    /// <param name="ranks">The destination, which has the same length.</param>
    /// <param name="ties">
    /// The sum of <c>t³ − t</c>, where t is the number of values in each group of equal ones. It is zero if no two values
    /// are equal, and exact for any length. Rank tests subtract it from <c>n³ − n</c> to allow for ties.
    /// </param>
    internal static bool TryGetMeanRanks<T>(ReadOnlySpan<T> span, Span<double> ranks, out UInt128 ties)
        where T : struct, INumber<T>
    {
        ties = UInt128.Zero;

        if (TryGetMissing(span, out _))
        {
            return false;
        }

        using var valueBuffer = new PooledBuffer<T>(span.Length);
        using var positionBuffer = new PooledBuffer<int>(span.Length);
        var values = valueBuffer.Values;
        var positions = positionBuffer.Values;
        span.CopyTo(values);

        for (var i = 0; i < positions.Length; i++)
        {
            positions[i] = i;
        }

        values.Sort(positions);

        for (var start = 0; start < values.Length;)
        {
            var end = start + 1;

            while (end < values.Length && values[end] == values[start])
            {
                end++;
            }

            // The mean of the ranks from start + 1 to end, inclusive.
            var rank = (start + 1.0 + end) / 2.0;

            foreach (var position in positions[start..end])
            {
                ranks[position] = rank;
            }

            ties += GetCubeLessItself(end - start);
            start = end;
        }

        return true;
    }

    /// <summary>Gets <c>n³ − n</c>, which is 12 times the sum of the squared distances of n ranks from their mean.</summary>
    internal static UInt128 GetCubeLessItself(int n)
    {
        return (UInt128)(uint)n * (((ulong)(uint)n * (uint)n) - 1UL);
    }
}
