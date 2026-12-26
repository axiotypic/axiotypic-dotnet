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
        : this(a, b, GammaFunctions.StirlingError(a), GammaFunctions.StirlingError(b), GammaFunctions.StirlingError(a + b))
    {
    }

    /// <summary>Initializes the function from its shapes and the Stirling errors of each and of their sum.</summary>
    public BetaFunction(double a, double b, double errorOfA, double errorOfB, double errorOfSum)
    {
        _a = a;
        _b = b;

        var correction = errorOfSum - errorOfA - errorOfB;

        // √(ab / (a + b)) without overflow.
        _scale = Math.Exp(correction) * Math.Sqrt(a / (a + b)) * Math.Sqrt(b) / NormalFunctions.SqrtTwoPi;
    }

    /// <summary>Gets <c>xᵃ yᵇ / B(a, b)</c> times a factor and over a divisor.</summary>
    /// <param name="x">The argument.</param>
    /// <param name="y">1 - <paramref name="x"/>, which the caller can calculate without canceling.</param>
    /// <param name="excess">
    /// <c>b x - a y</c>, which the caller can calculate without canceling when the argument is close to its mean.
    /// </param>
    /// <param name="factor">The factor.</param>
    /// <param name="divisor">The divisor.</param>
    public double Front(double x, double y, double excess, double factor, double divisor = 1.0)
    {
        return GammaFunctions.ScaledExp(Exponent(x, y, excess), _scale * factor, divisor);
    }

    /// <summary>Gets the natural logarithm of <see cref="Front"/> with a factor and a divisor of one.</summary>
    /// <param name="x">The argument.</param>
    /// <param name="y">1 - <paramref name="x"/>.</param>
    /// <param name="excess"><c>b x - a y</c>.</param>
    public double LogFront(double x, double y, double excess)
    {
        return Exponent(x, y, excess) + Math.Log(_scale);
    }

    /// <summary>
    /// Gets <see cref="Front"/> for a share so near zero that 1 minus it rounds to 1, from its logarithm. The share
    /// itself can be too small for a <see cref="double"/>.
    /// </summary>
    /// <param name="logShare">The natural logarithm of the share that is near zero.</param>
    /// <param name="isLower">Whether that share is the argument, and not 1 minus it.</param>
    /// <param name="factor">The factor.</param>
    /// <param name="divisor">The divisor.</param>
    public double FrontAtEnd(double logShare, bool isLower, double factor, double divisor = 1.0)
    {
        return GammaFunctions.ScaledExp(ExponentAtEnd(logShare, isLower), _scale * factor, divisor);
    }

    /// <summary>Gets the natural logarithm of <see cref="FrontAtEnd"/> with a factor and a divisor of one.</summary>
    /// <param name="logShare">The natural logarithm of the share that is near zero.</param>
    /// <param name="isLower">Whether that share is the argument, and not 1 minus it.</param>
    public double LogFrontAtEnd(double logShare, bool isLower)
    {
        return ExponentAtEnd(logShare, isLower) + Math.Log(_scale);
    }

    /// <summary>Gets the lower and the upper function for a share that suits <see cref="FrontAtEnd"/>.</summary>
    /// <param name="logShare">The natural logarithm of the share that is near zero.</param>
    /// <param name="isLower">Whether that share is the argument, and not 1 minus it.</param>
    /// <param name="whole">What the two add up to, which is one or a power of two.</param>
    public (double Lower, double Upper) TailsAtEnd(double logShare, bool isLower, double whole)
    {
        var tail = FrontAtEnd(logShare, isLower, whole) / (isLower ? _a : _b);
        return isLower ? (tail, whole - tail) : (whole - tail, tail);
    }

    /// <summary>Gets the lower and the upper regularized incomplete beta function.</summary>
    /// <param name="x">The argument, between 0 and 1.</param>
    /// <param name="y">1 - <paramref name="x"/>, which the caller can calculate without canceling.</param>
    /// <param name="excess">
    /// <c>b x - a y</c>, which the caller can calculate without canceling when the argument is close to its mean.
    /// </param>
    /// <param name="whole">What the two add up to, which is one or a power of two.</param>
    public (double Lower, double Upper) Tails(double x, double y, double excess, double whole)
    {
        if (x == 0.0 || y == 0.0)
        {
            return x == 0.0 ? (0.0, whole) : (whole, 0.0);
        }

        var front = Front(x, y, excess, whole);

        // The fraction converges quickly for an argument below the mean. Close to an end with a small shape, the
        // fraction for the other tail is quicker.
        var fromBelow = excess <= 0.0 ? !IsCloseToEnd(_b, _a, y) : IsCloseToEnd(_a, _b, x);

        if (fromBelow)
        {
            var lower = front / Fraction(_a, _b, x, -excess);
            return (lower, whole - lower);
        }

        var upper = front / Fraction(_b, _a, y, excess);
        return (whole - upper, upper);
    }

    private double Exponent(double x, double y, double excess)
    {
        var total = _a + _b;

        return -(_a * GammaFunctions.Deviance(excess / _a, total / _a * x))
            - (_b * GammaFunctions.Deviance(-excess / _b, total / _b * y));
    }

    private double ExponentAtEnd(double logShare, bool isLower)
    {
        var (near, far) = isLower ? (_a, _b) : (_b, _a);

        return (near * (GammaFunctions.LogOnePlus(far / near) + logShare))
            + (far * GammaFunctions.LogOnePlus(near / far));
    }

    /// <summary>
    /// Gets whether a share is so near zero, for its shape, that the fraction beyond it is slow. 1 minus the other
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
