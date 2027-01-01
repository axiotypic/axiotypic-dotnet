// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

// Keep the nonnegative exponent t as an exact ratio, or as the square root of one, until evaluating exp(−t). For the
// squared exponential kernel t = ‖x − y‖² / (2ℓ²). For its spectral density t = (ℓω)² / 2. For the exponential kernel t
// is the square root of ‖x − y‖² / ℓ². For Matérn 3/2 and 5/2 it is the square root of 3 or 5 times that ratio.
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

    // Enclose 2^scale exp(-t) without allocating. The caller supplies an exact t.
    // Use the same series and squaring as ExpNegativeParts, with fixed-size integers.
    internal static bool TryExpNegative(double t, long scale, out double value)
    {
        value = 0;
        // Below half the smallest subnormal, even after applying the scale.
        // Since ln(2) < 0.7, the test also bounds the number of squarings.
        if (t > 0.7 * (1075 + scale))
        {
            return true;
        }

        // Reduce to u < 1. The high half of a product with argument gives the
        // product with u rounded down. Truncating u changes the sum by less than
        // one unit at the working scale of 2^-126.
        var squarings = Math.Max(0, Math.ILogB(t) + 1);
        var argument = (UInt128)Math.ScaleB(t, 128 - squarings);
        // Leave the top bit free for rounding the upper bound outward.
        const int FractionBits = 126;
        var term = UInt128.One << FractionBits;
        var sum = term;
        uint k = 0;
        while (term != 0)
        {
            k++;
            term = UInt128.BigMul(term, argument, out _) / k;
            sum = (k & 1) == 0 ? sum + term : sum - term;
        }

        // Each term loses less than one unit to truncation plus the previous error
        // divided by k, hence less than two units. The first term rounded to zero
        // bounds the remaining alternating series.
        var error = 2 * k + 1;
        var lower = sum - error;
        var upper = sum + error;
        long exponent = -FractionBits;
        for (var i = 0; i < squarings; i++)
        {
            lower = UInt128.BigMul(lower, lower, out _);
            upper = UInt128.BigMul(upper, upper, out _) + 1;
            // BigMul drops 128 low bits. Put the top bit of the upper bound
            // back at FractionBits and account for both shifts in the exponent.
            var shift = (int)UInt128.LeadingZeroCount(upper) - (127 - FractionBits);
            lower <<= shift;
            upper <<= shift;
            exponent = 2 * exponent + 128 - shift;
        }

        // Round outward to signed integers first. Accept a common rounded double
        // only if scaling it cannot introduce a second rounding at underflow.
        const int Discard = 128 - 63;
        var lo = (double)(long)(lower >> Discard);
        var hi = (double)((long)(upper >> Discard) + 1);
        value = Math.ScaleB(lo, int.CreateSaturating(exponent + Discard + scale));
        return lo == hi && double.IsNormal(value);
    }

    internal ExactProductSum ExpNegative(int precision)
    {
        var (value, exponent) = ExpNegativeParts(precision);
        return ExactProductSum.FromFixedPoint(value, (int)-exponent);
    }

    // A later operation may bring even an extremely small exponential back into range.
    internal (BigInteger Value, BigInteger Exponent) ExpNegativeParts(int precision) =>
        ExpNegativeParts(precision, ToFixedPoint(precision));

    // The same result for a caller that also needs t. Pass t as ToFixedPoint(precision) gives it.
    internal (BigInteger Value, BigInteger Exponent) ExpNegativeParts(int precision, BigInteger t)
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
