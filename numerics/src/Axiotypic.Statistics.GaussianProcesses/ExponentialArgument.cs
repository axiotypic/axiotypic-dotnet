// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

// Keep the nonnegative exponent t as an exact ratio until evaluating exp(−t). For the squared
// exponential kernel t = ‖x − y‖² / (2ℓ²). For its spectral density t = (ℓω)² / 2.
internal readonly record struct ExponentialArgument(ExactProductSum Numerator, ExactProductSum Denominator)
{
    internal int Power => Numerator.Sign == 0 ? int.MinValue : Numerator.MagnitudeExponent - Denominator.MagnitudeExponent;

    // A sufficient test for exp(−t) < 2^-precision, since ln 2 < 0.7.
    internal bool IsNegligible(int precision) => Numerator.GetSum(Denominator) > 0.7 * precision;

    internal ExactProductSum ExpNegative(int precision)
    {
        if (Numerator.Sign == 0)
        {
            return ExactProductSum.FromFixedPoint(BigInteger.One, 0);
        }

        // Sum the Taylor series 1 − u + u²/2! − … for u = t / 2^s, then square
        // the result s times to recover exp(−t). Reducing the argument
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
