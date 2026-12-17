// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>The regularized incomplete beta function for one pair of shapes.</summary>
internal readonly struct BetaFunction
{
    private readonly double _a;
    private readonly double _b;
    private readonly double _scale;

    public BetaFunction(double a, double b)
    {
        _a = a;
        _b = b;

        var correction = GammaFunctions.StirlingError(a + b)
            - GammaFunctions.StirlingError(a)
            - GammaFunctions.StirlingError(b);

        // √(ab / (a + b)) without overflow.
        _scale = Math.Exp(correction) * Math.Sqrt(a / (a + b)) * Math.Sqrt(b) / NormalFunctions.SqrtTwoPi;
    }

    /// <summary>Gets <c>xᵃ yᵇ / B(a, b)</c>, divided by a number.</summary>
    /// <param name="x">The argument.</param>
    /// <param name="y">One less <paramref name="x"/>, which the caller can calculate without cancelling.</param>
    /// <param name="divisor">The number to divide by.</param>
    public double Front(double x, double y, double divisor = 1.0)
    {
        var excess = (_b * x) - (_a * y);
        var total = _a + _b;

        var exponent = -(_a * GammaFunctions.Deviance(excess / _a, total / _a * x))
            - (_b * GammaFunctions.Deviance(-excess / _b, total / _b * y));

        return GammaFunctions.ScaledExp(exponent, _scale, divisor);
    }

    /// <summary>
    /// Gets <see cref="Front"/> for a share so near zero that one less it rounds to one, from its logarithm. The share
    /// itself can be too small for a <see cref="double"/>.
    /// </summary>
    /// <param name="logShare">The natural logarithm of the share that is near zero.</param>
    /// <param name="isLower">Whether that share is the argument, and not one less it.</param>
    /// <param name="divisor">The number to divide by.</param>
    public double FrontAtEnd(double logShare, bool isLower, double divisor = 1.0)
    {
        var (near, far) = isLower ? (_a, _b) : (_b, _a);
        var exponent = (near * (GammaFunctions.LogOnePlus(far / near) + logShare))
            + (far * GammaFunctions.LogOnePlus(near / far));

        return GammaFunctions.ScaledExp(exponent, _scale, divisor);
    }

    /// <summary>Gets the lower and the upper function for a share that suits <see cref="FrontAtEnd"/>.</summary>
    /// <param name="logShare">The natural logarithm of the share that is near zero.</param>
    /// <param name="isLower">Whether that share is the argument, and not one less it.</param>
    public (double Lower, double Upper) TailsAtEnd(double logShare, bool isLower)
    {
        var tail = FrontAtEnd(logShare, isLower) / (isLower ? _a : _b);
        return isLower ? (tail, 1.0 - tail) : (1.0 - tail, tail);
    }

    /// <summary>Gets the lower and the upper regularized incomplete beta function.</summary>
    /// <param name="x">The argument, between 0 and 1.</param>
    /// <param name="y">One less <paramref name="x"/>, which the caller can calculate without cancelling.</param>
    public (double Lower, double Upper) Tails(double x, double y)
    {
        if (x == 0.0 || y == 0.0)
        {
            return x == 0.0 ? (0.0, 1.0) : (1.0, 0.0);
        }

        var front = Front(x, y);
        var excess = (_b * x) - (_a * y);

        // The fraction converges quickly for an argument below the mean. Close to an end with a small shape, the
        // fraction for the other tail is quicker.
        var fromBelow = excess <= 0.0 ? !IsCloseToEnd(_b, _a, y) : IsCloseToEnd(_a, _b, x);

        if (fromBelow)
        {
            var lower = front / Fraction(_a, _b, x, -excess);
            return (lower, 1.0 - lower);
        }

        var upper = front / Fraction(_b, _a, y, excess);
        return (1.0 - upper, upper);
    }

    /// <summary>
    /// Gets whether a share is so near zero, for its shape, that the fraction beyond it is slow. One less the other
    /// tail is then accurate enough. With a shape under a half it loses digits further out, because the tail beyond
    /// is small there and the first term of the other fraction cancels.
    /// </summary>
    private static bool IsCloseToEnd(double shape, double otherShape, double share)
    {
        var limit = shape < 0.5 ? 0.25 : 1.0;
        return shape < 1.0 && otherShape * share < limit && share < 0.5 * limit;
    }

    /// <summary>
    /// Evaluates the even part of the continued fraction in DLMF 8.17.22 from the front, by Lentz's method.
    /// </summary>
    /// <param name="a">The first shape.</param>
    /// <param name="b">The second shape.</param>
    /// <param name="x">The argument.</param>
    /// <param name="shortfall"><c>a (1 - x) - b x</c>, which is seldom negative.</param>
    private static double Fraction(double a, double b, double x, double shortfall)
    {
        var result = a * (shortfall + 1.0) / (a + 1.0);
        var c = result;
        var d = 0.0;

        for (var m = 1.0; ; m++)
        {
            var odd = a + (2.0 * m) - 1.0;
            var numerator = (a + m - 1.0) / odd * ((a + b + m - 1.0) / odd) * m * (b - m) * x * x;
            var denominator = m
                + (m * (b - m) * x / odd)
                + ((a + m) / (odd + 2.0) * (shortfall + 1.0 + (m * (2.0 - x))));

            d = 1.0 / ((numerator * d) + denominator);
            c = denominator + (numerator / c);
            var factor = c * d;
            result *= factor;

            if (Math.Abs(factor - 1.0) <= 4.0 * GammaFunctions.Negligible)
            {
                return result;
            }
        }
    }
}
