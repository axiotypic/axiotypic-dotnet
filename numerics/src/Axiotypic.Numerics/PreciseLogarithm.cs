// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>Logarithms with about twice the digits of a <see cref="double"/>.</summary>
internal static class PreciseLogarithm
{
    // The first part has 33 bits, so its product with any exponent is exact. The three add up to ln(2).
    private const double LogTwoHigh = 0.6931471803691238;
    private const double LogTwoMiddle = 1.9082149292705877e-10;
    private const double LogTwoLow = 1.1612227229362532e-26;
    private const double SqrtTwo = 1.4142135623730951;

    /// <summary>The terms of the series that need the digits of two doubles.</summary>
    private const int PreciseTerms = 11;

    /// <summary>The terms after those, which are too small to need them.</summary>
    private const int Terms = 21;

    private static readonly (double High, double Low)[] s_oddReciprocals = GetOddReciprocals();

    /// <summary>
    /// Gets <c>ln(x) - y</c> as a sum of two doubles, the second below the rounding of the first. The error is about
    /// 1e-32 times the larger of one and the difference, so digits remain when the two nearly cancel.
    /// </summary>
    /// <param name="x">A positive finite number.</param>
    /// <param name="y">A finite number.</param>
    public static (double High, double Low) Difference(double x, double y)
    {
        var exponent = Math.ILogB(x);
        var fraction = Math.ScaleB(x, -exponent);

        if (fraction > SqrtTwo)
        {
            fraction *= 0.5;
            exponent++;
        }

        var (logHigh, logLow) = LogNearOne(fraction);
        var middle = exponent * LogTwoMiddle;
        var middleError = Math.FusedMultiplyAdd(exponent, LogTwoMiddle, -middle);

        var (sum, error1) = Add(exponent * LogTwoHigh, -y);
        (sum, var error2) = Add(sum, logHigh);
        (sum, var error3) = Add(sum, middle);
        return Add(sum, error1 + error2 + error3 + middleError + logLow + (exponent * LogTwoLow));
    }

    /// <summary>
    /// Gets the logarithm of a number between √½ and √2, from <c>ln(m) = 2 (s + s³ / 3 + s⁵ / 5 + ...)</c>, where
    /// <c>s = (m - 1) / (m + 1)</c>.
    /// </summary>
    private static (double High, double Low) LogNearOne(double m)
    {
        // The subtraction is exact.
        var numerator = m - 1.0;
        var (denominator, denominatorError) = Add(m, 1.0);
        var s = numerator / denominator;
        var sLow = (Math.FusedMultiplyAdd(-s, denominator, numerator) - (s * denominatorError)) / denominator;

        var square = s * s;
        var squareLow = Math.FusedMultiplyAdd(s, s, -square) + (2.0 * s * sLow);

        // The square is below 0.03, so the terms left to the double sum are below 1e-16 of the whole.
        var tail = 0.0;

        for (var i = Terms; i > PreciseTerms; i--)
        {
            tail = (tail * square) + s_oddReciprocals[i].High;
        }

        var (high, low) = (tail, 0.0);

        for (var i = PreciseTerms; i > 0; i--)
        {
            // Multiply by the square, then add the next reciprocal, which is the larger.
            var product = high * square;
            var productLow = Math.FusedMultiplyAdd(high, square, -product) + (high * squareLow) + (low * square);
            var (next, nextLow) = s_oddReciprocals[i];
            high = next + product;
            low = next - high + product + nextLow + productLow;
        }

        // The sum so far times the square is the part after the first term.
        var part = high * square;
        var partLow = Math.FusedMultiplyAdd(high, square, -part) + (high * squareLow) + (low * square);
        var rest = s * part;
        var restLow = Math.FusedMultiplyAdd(s, part, -rest) + (s * partLow) + (sLow * part);
        var result = s + rest;
        return (2.0 * result, 2.0 * (s - result + rest + (sLow + restLow)));
    }

    /// <summary>Gets a rounded sum and its rounding error, by Knuth's method.</summary>
    private static (double Sum, double Error) Add(double a, double b)
    {
        var sum = a + b;
        var shift = sum - a;
        return (sum, (a - (sum - shift)) + (b - shift));
    }

    private static (double High, double Low)[] GetOddReciprocals()
    {
        var reciprocals = new (double High, double Low)[Terms + 1];

        for (var i = 0; i < reciprocals.Length; i++)
        {
            var odd = (2.0 * i) + 1.0;
            var high = 1.0 / odd;
            reciprocals[i] = (high, Math.FusedMultiplyAdd(-high, odd, 1.0) / odd);
        }

        return reciprocals;
    }
}
