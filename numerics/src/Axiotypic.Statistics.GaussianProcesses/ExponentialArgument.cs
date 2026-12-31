// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

// Keep the nonnegative exponent t as an exact ratio, or as the square root of one, until evaluating exp(−t). For the
// squared exponential kernel t = ‖x − y‖² / (2ℓ²). For its spectral density t = (ℓω)² / 2. For the exponential kernel t
// is the square root of ‖x − y‖² / ℓ².
internal readonly record struct ExponentialArgument(ExactProductSum Numerator, ExactProductSum Denominator,
    bool Root = false)
{
    // t is below 2^(Power + 1). It is at least 2^(Power - 1).
    internal int Power
    {
        get
        {
            if (Numerator.Sign == 0)
            {
                return int.MinValue;
            }

            var power = Numerator.MagnitudeExponent - Denominator.MagnitudeExponent;
            return Root ? power >> 1 : power;
        }
    }

    // A sufficient test for exp(−t) < 2^-precision, since ln 2 < 0.7.
    internal bool IsNegligible(int precision)
    {
        var ratio = Numerator.GetSum(Denominator);
        return (Root ? Math.Sqrt(ratio) : ratio) > 0.7 * precision;
    }

    internal ExactProductSum ExpNegative(int precision)
    {
        var (value, exponent) = ExpNegativeParts(precision);
        return ExactProductSum.FromFixedPoint(value, (int)-exponent);
    }

    // A later operation may bring even an extremely small exponential back into range.
    internal (BigInteger Value, BigInteger Exponent) ExpNegativeParts(int precision)
    {
        if (Numerator.Sign == 0)
        {
            return (BigInteger.One, 0);
        }

        // Sum the Taylor series 1 − u + u²/2! − … for u = t / 2^s, then square
        // the result s times to recover exp(−t). Reducing the argument
        // by about sqrt(precision) bits balances series terms against
        // squarings. Each squaring can double the relative error.
        var squarings = Math.Max(0, Power + 2 + (int)Math.Sqrt(precision));
        var bits = checked(precision + squarings);
        var t = ToFixedPoint(precision);
        var term = BigInteger.One << bits;
        var sum = term;
        for (var k = 1; !term.IsZero; k++)
        {
            term = ((term * t) >> bits) / k;
            sum += (k & 1) == 0 ? term : -term;
        }

        // Renormalize after each squaring so an exponentially small result
        // still has its full significand when a variance or weight lifts it.
        BigInteger fractionBits = bits;
        for (var k = 0; k < squarings; k++)
        {
            sum *= sum;
            var shift = (int)sum.GetBitLength() - bits;
            sum >>= shift;
            fractionBits = 2 * fractionBits - shift;
        }

        return (sum, -fractionBits);
    }

    // The largest multiple of 2^-fractionalBits that is at most t, in units of that power.
    internal BigInteger ToFixedPoint(int fractionalBits) =>
        Root ? FloorSqrt(Numerator.DivideToFixedPoint(Denominator, checked(2 * fractionalBits)))
            : Numerator.DivideToFixedPoint(Denominator, fractionalBits);

    // The largest integer whose square is at most value. Newton's method descends to it from any larger start.
    private static BigInteger FloorSqrt(BigInteger value)
    {
        if (value.IsZero)
        {
            return value;
        }

        // Take the root of the leading digits first, and round it up. Each step then doubles the correct digits.
        var shift = Math.Max(0, (int)value.GetBitLength() - 100) & ~1;
        var root = (new BigInteger(Math.Sqrt((double)(value >> shift)) * (1 + 1e-15)) + 1) << (shift / 2);
        while (true)
        {
            var next = (root + value / root) >> 1;
            if (next >= root)
            {
                return root;
            }

            root = next;
        }
    }
}
