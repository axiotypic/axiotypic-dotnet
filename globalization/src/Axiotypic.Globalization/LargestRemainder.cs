// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Globalization;

/// <summary>
/// Divides a whole number into whole shares by the largest remainder method, which never loses a unit.
/// </summary>
internal static class LargestRemainder
{
    /// <summary>Throws unless a ratio can be used to divide a number.</summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="ratio"/> has a negative number, or none that is more than zero.
    /// </exception>
    public static void CheckRatio(ReadOnlySpan<decimal> ratio)
    {
        var hasPositive = false;

        foreach (var number in ratio)
        {
            if (number < 0)
            {
                throw new ArgumentException("A ratio cannot have a negative number.", nameof(ratio));
            }

            hasPositive |= number > 0;
        }

        if (!hasPositive)
        {
            throw new ArgumentException("A ratio needs a number that is more than zero.", nameof(ratio));
        }
    }

    /// <summary>
    /// Divides a number in a ratio. Each exact share is cut to a whole number, and the units left over go one each to
    /// the shares that lost most, the earlier one first if two lost the same.
    /// </summary>
    /// <param name="total">The number to divide.</param>
    /// <param name="ratio">A ratio that <see cref="CheckRatio"/> accepts.</param>
    public static long[] Divide(long total, ReadOnlySpan<decimal> ratio)
    {
        var weights = ToWholeNumbers(ratio, out var totalWeight);
        var shares = new long[weights.Length];
        var left = total;

        for (var i = 0; i < shares.Length; i++)
        {
            // Division cuts toward zero, so a negative total gives the same shares with the sign changed.
            shares[i] = (long)BigInteger.DivRem(total * weights[i], totalWeight, out var remainder);
            // Each weight is used just once. Keep the loss in its place for the sort.
            weights[i] = BigInteger.Abs(remainder);
            left -= shares[i];
        }

        if (left == 0)
        {
            return shares;
        }

        var order = new int[shares.Length];

        for (var i = 0; i < order.Length; i++)
        {
            order[i] = i;
        }

        var losses = weights;
        Array.Sort(order, (x, y) => losses[y].CompareTo(losses[x]) is var byLoss and not 0 ? byLoss : x.CompareTo(y));

        // Each share lost less than one unit, so fewer units are left than shares that lost something.
        foreach (var i in order.AsSpan(0, (int)Math.Abs(left)))
        {
            shares[i] += Math.Sign(left);
        }

        return shares;
    }

    /// <summary>Gets whole numbers that are in the same ratio, so that nothing is rounded.</summary>
    private static BigInteger[] ToWholeNumbers(ReadOnlySpan<decimal> ratio, out BigInteger totalWeight)
    {
        var scale = 0;

        foreach (var number in ratio)
        {
            scale = Math.Max(scale, number.Scale);
        }

        var result = new BigInteger[ratio.Length];
        totalWeight = BigInteger.Zero;
        Span<int> bits = stackalloc int[4];

        for (var i = 0; i < result.Length; i++)
        {
            _ = decimal.GetBits(ratio[i], bits);
            var digits = unchecked(
                ((BigInteger)(uint)bits[2] << 64) | ((BigInteger)(uint)bits[1] << 32) | (uint)bits[0]);
            var difference = scale - ratio[i].Scale;
            result[i] = difference == 0 ? digits : digits * BigInteger.Pow(10, difference);
            totalWeight += result[i];
        }

        return result;
    }
}
