// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Drawing;

/// <summary>Rounds the lower edges of bounds down and the upper edges up. Exact results stay exact.</summary>
internal static class Outward
{
    private static readonly double s_shift = Math.ScaleB(1, 106);

    /// <summary>Multiplies a double by 2 to the power 1074, which makes any finite double a whole number.</summary>
    internal static BigInteger ToWhole(double value)
    {
        var bits = BitConverter.DoubleToInt64Bits(Math.Abs(value));
        var exponent = (int)(bits >> 52);
        var digits = bits & ((1L << 52) - 1);

        // Every double has a leading 1 that is not stored, except the smallest ones, whose exponent is zero.
        var whole = exponent == 0 ? digits : new BigInteger(digits | (1L << 52)) << (exponent - 1);
        return value < 0 ? -whole : whole;
    }

    internal static double AddDown(double first, double second)
    {
        var sum = first + second;
        return Finite.Result(LostInSum(first, second, sum) < 0 ? Math.BitDecrement(sum) : sum);
    }

    internal static double AddUp(double first, double second)
    {
        var sum = first + second;
        return Finite.Result(LostInSum(first, second, sum) > 0 ? Math.BitIncrement(sum) : sum);
    }

    internal static double MultiplyDown(double first, double second)
    {
        var product = first * second;
        return Finite.Result(ProductError(first, second, product) < 0 ? Math.BitDecrement(product) : product);
    }

    internal static double MultiplyUp(double first, double second)
    {
        var product = first * second;
        return Finite.Result(ProductError(first, second, product) > 0 ? Math.BitIncrement(product) : product);
    }

    /// <summary>Finds exactly what rounding took from a sum. This is Knuth's two-sum method.</summary>
    internal static double LostInSum(double first, double second, double sum)
    {
        var addedToFirst = sum - first;
        return first - (sum - addedToFirst) + (second - addedToFirst);
    }

    /// <summary>Returns a number with the sign of the exact product minus the supplied product.</summary>
    internal static double ProductError(double first, double second, double product)
    {
        if (product == 0)
        {
            // A product that rounded to zero still has its sign.
            return first == 0 || second == 0 ? 0 : Math.CopySign(1, product);
        }

        // Two 53-bit factors give at most 106 bits. Near the smallest double even the remainder can round to zero.
        // Shift both products up by 106 bits, scaling the smaller factor to avoid overflow.
        if (Math.Abs(product) < double.Epsilon * s_shift)
        {
            if (Math.Abs(first) > Math.Abs(second))
            {
                (first, second) = (second, first);
            }

            first *= s_shift;
            product *= s_shift;
        }

        return Math.FusedMultiplyAdd(first, second, -product);
    }
}
