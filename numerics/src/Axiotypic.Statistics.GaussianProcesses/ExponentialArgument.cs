// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

// Keep t = ‖x-y‖²/(2ℓ²) as an exact ratio, so that exp(−t) can be evaluated to any precision.
internal readonly record struct ExponentialArgument(ExactProductSum Numerator, ExactProductSum Denominator)
{
    internal int Power => Numerator.Sign == 0 ? int.MinValue : Numerator.MagnitudeExponent - Denominator.MagnitudeExponent;

    // Whether exp(−t) < 2^-precision. This needs t > precision × ln 2, and ln 2 < 0.7.
    internal bool IsNegligible(int precision) => Numerator.GetSum(Denominator) > 0.7 * precision;

    internal ExactProductSum ExpNegative(int precision)
    {
        if (Numerator.Sign == 0)
        {
            return ExactProductSum.FromFixedPoint(BigInteger.One, 0);
        }

        // Compute exp(-t / 2^s) and square s times. Reducing the argument
        // by about sqrt(precision) bits balances series terms against
        // squarings. Each squaring can double the relative error.
        var squarings = Math.Max(0, Power + 2 + (int)Math.Sqrt(precision));
        var bits = precision + squarings;
        var t = Numerator.DivideToFixedPoint(Denominator, precision);
        var term = BigInteger.One << bits;
        var sum = term;
        for (var k = 1; !term.IsZero; k++)
        {
            term = ((term * t) >> bits) / k;
            sum += (k & 1) == 0 ? term : -term;
        }

        // Renormalize after each squaring so an exponentially small result
        // still has its full significand when a variance or weight lifts it.
        var fractionBits = bits;
        for (var k = 0; k < squarings; k++)
        {
            sum *= sum;
            var shift = (int)sum.GetBitLength() - bits;
            sum >>= shift;
            fractionBits = 2 * fractionBits - shift;
        }

        return ExactProductSum.FromFixedPoint(sum, fractionBits);
    }
}
