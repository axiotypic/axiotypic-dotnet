// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics.GaussianProcesses;

internal readonly record struct ExponentialTail(int Row, int Column, double Variance, ExponentialArgument Argument);

// Keep t = ‖x-y‖²/(2ℓ²) as a ratio. Even if exp(−t) is too small to store,
// the ratio of two such correlations can be evaluated from the difference of their arguments.
internal readonly record struct ExponentialArgument(ExactProductSum Numerator, ExactProductSum Denominator)
{
    internal int Power => Numerator.Sign == 0 ? int.MinValue : Numerator.MagnitudeExponent - Denominator.MagnitudeExponent;

    // t > 2^(Power - 1) > precision, so exp(−t) < 2^-precision.
    internal bool IsNegligible(int precision) => Power >= 14 && Power > Math.ILogB(precision) + 1;

    internal ExponentialArgument Add(in ExponentialArgument other) => Combine(other, 1);

    internal ExponentialArgument Subtract(in ExponentialArgument other) => Combine(other, -1);

    private ExponentialArgument Combine(in ExponentialArgument other, int sign)
    {
        var numerator = Numerator;
        numerator.Multiply(other.Denominator);
        var term = other.Numerator;
        term.Multiply(Denominator);
        term.Multiply(sign);
        numerator.Add(term);
        var denominator = Denominator;
        denominator.Multiply(other.Denominator);
        return new(numerator, denominator);
    }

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
