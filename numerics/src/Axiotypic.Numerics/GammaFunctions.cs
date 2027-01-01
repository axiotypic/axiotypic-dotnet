// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// The regularized incomplete gamma function, the log gamma and digamma functions, and the parts that the beta function
/// shares. A method for the incomplete function takes twice the shape, as degrees of freedom, and twice the argument,
/// because halving the smallest numbers would round them. The other methods take the argument itself.
/// </summary>
internal static class GammaFunctions
{
    // A Debug build allocates each time it uses a span of constants. Read the coefficients only once.
    private static readonly double[] s_stirling = DistributionCoefficients.ScaledStirlingError.ToArray();
    private static readonly double[] s_digamma = DistributionCoefficients.ScaledDigammaError.ToArray();
    private static readonly double[] s_logGammaRatio = DistributionCoefficients.LogGammaRatio.ToArray();

    // The odd reciprocals from 1/3.
    private static readonly double[] s_oddReciprocals =
    [
        1.0 / 3.0, 1.0 / 5.0, 1.0 / 7.0, 1.0 / 9.0, 1.0 / 11.0, 1.0 / 13.0, 1.0 / 15.0, 1.0 / 17.0, 1.0 / 19.0,
        1.0 / 21.0, 1.0 / 23.0, 1.0 / 25.0, 1.0 / 27.0, 1.0 / 29.0, 1.0 / 31.0, 1.0 / 33.0, 1.0 / 35.0, 1.0 / 37.0,
        1.0 / 39.0, 1.0 / 41.0, 1.0 / 43.0, 1.0 / 45.0, 1.0 / 47.0, 1.0 / 49.0, 1.0 / 51.0, 1.0 / 53.0, 1.0 / 55.0,
    ];

    /// <summary>
    /// A series stops when a further term changes it by less than this, relative to its size, and a continued fraction at
    /// four times this.
    /// </summary>
    public const double Negligible = 1.0 / (1L << 54);

    // From this shape up, the first ten terms of Temme's expansion are accurate.
    private const double SmallestExpandedShape = 60.0;
    private const double LargestExpandedEta = 0.8;

    // Coefficients for the large-z series in DigammaCorrection, starting with the highest power of 1/z².
    private static readonly double[] s_digammaCoefficients =
        [-691.0 / 32760, 1.0 / 132, -1.0 / 240, 1.0 / 252, -1.0 / 120, 1.0 / 12, 0];

    /// <summary>
    /// Gets the natural logarithm of <c>Γ(z)</c> divided by Stirling's <c>√(2π / z) (z / e)ᶻ</c>.
    /// </summary>
    public static double StirlingError(double z)
    {
        if (z < 12.0)
        {
            // Below the fit take just one step. The ratio overflows for the smallest arguments, where z + 1 rounds to one.
            var step = 0.0;
            if (z < 0.5)
            {
                var logRatio = z < 1e-300 ? -Math.Log(z) : Math.Log((z + 1.0) / z);
                step = ((z + 0.5) * logRatio) - 1.0;
                z++;
            }

            return step + (CorrectionPolynomial(z, s_stirling) / z);
        }

        var r = 1.0 / z;
        var s = r * r;
        var series = 1.0 / 156.0;
        series = (691.0 / 360_360.0) - (s * series);
        series = (1.0 / 1_188.0) - (s * series);
        series = (1.0 / 1_680.0) - (s * series);
        series = (1.0 / 1_260.0) - (s * series);
        series = (1.0 / 360.0) - (s * series);
        series = (1.0 / 12.0) - (s * series);
        return r * series;
    }

    /// <summary>
    /// Gets <c>ln Γ(z) - z ln(z) + z</c> for a positive argument. This is the part of the log gamma function that
    /// stays small for a large argument, so differences of it keep digits that differences of <c>ln Γ</c> lose.
    /// </summary>
    public static double LogGammaRemainder(double z)
    {
        return StirlingError(z) - (0.5 * Math.Log(z)) + NormalFunctions.LogSqrtTwoPi;
    }

    /// <summary>Gets <c>ln Γ(z)</c> for a positive argument, or NaN for any other.</summary>
    public static double LogGamma(double z)
    {
        if (z is >= 0.5 and <= 3.0)
        {
            // The logarithm is zero at 1 and 2, where Stirling's formula would subtract nearly equal numbers. Multiply by
            // the distances from the zeros, which are exact nearby. Adding zero turns the -0 at a zero into 0.
            var ratio = EvenOddPolynomial((1.0 / (z + 1.25)) - 0.4, s_logGammaRatio);
            return ((1.0 - z) * (2.0 - z) * ratio) + 0.0;
        }

        return z is > 0.0 and < double.PositiveInfinity
            ? (z * (Math.Log(z) - 1.0)) + LogGammaRemainder(z)
            : double.NaN;
    }

    /// <summary>Gets <c>ψ(z)</c>, the derivative of <c>ln Γ(z)</c>, for a positive argument, or NaN for any other.</summary>
    public static double Digamma(double z)
    {
        return z is > 0.0 and < double.PositiveInfinity ? Math.Log(z) - DigammaError(z) : double.NaN;
    }

    /// <summary>
    /// Gets <c>ln(z) - ψ(z)</c> for a positive argument. It is positive and falls to zero as the argument grows.
    /// </summary>
    public static double DigammaError(double z)
    {
        return z < 0.5 ? (1.0 / z) + DigammaRemainder(z) : DigammaCorrection(z, 0.5);
    }

    /// <summary>
    /// Gets <c>ln(z) - ψ(z) - 1 / z</c> for a positive argument. Near zero the reciprocal is by far the largest part
    /// of <see cref="DigammaError"/>, so a difference of two errors must handle it separately to keep the rest.
    /// </summary>
    public static double DigammaRemainder(double z)
    {
        // Below the fit use ln(z) - ψ(z + 1), which stays finite even when 1 / z overflows.
        return z < 0.5
            ? DigammaCorrection(z + 1.0, 0.5) - (LogOnePlus(z) - Math.Log(z))
            : DigammaCorrection(z, -0.5);
    }

    // For z >= 1/2 the error and the remainder differ only in the sign of 1 / (2 z). The correction
    // to that term is less than a third of its size, so both signs keep the significant digits.
    private static double DigammaCorrection(double z, double leading)
    {
        if (z < 12.0)
        {
            return (leading + CorrectionPolynomial(z, s_digamma)) / z;
        }

        // DLMF 5.11.2, https://dlmf.nist.gov/5.11.E2.
        var r = 1.0 / z;
        var s = r * r;
        var series = 1.0 / 12.0;
        series = (691.0 / 32_760.0) - (s * series);
        series = (1.0 / 132.0) - (s * series);
        series = (1.0 / 240.0) - (s * series);
        series = (1.0 / 252.0) - (s * series);
        series = (1.0 / 120.0) - (s * series);
        series = (1.0 / 12.0) - (s * series);
        return r * (leading + (r * series));
    }

    /// <summary>
    /// Gets the difference of the digamma errors at z and z + step. For z ≥ 12 this works even if the sum rounds to z.
    /// </summary>
    public static double DigammaErrorDifference(double z, double step)
    {
        if (z < 12)
        {
            return DigammaError(z) - DigammaError(z + step);
        }

        // For DigammaError the series is x/2 + P(x²) for x = 1/z. Factor x - y out of the difference before
        // evaluating it. Each Horner step for P adds the previous polynomial to its divided difference times y².
        var x = 1 / z;
        var y = 1 / (z + step);
        var polynomial = 1.0 / 12;
        var difference = 0.0;
        foreach (var coefficient in s_digammaCoefficients)
        {
            difference = polynomial + (y * y * difference);
            polynomial = coefficient + (x * x * polynomial);
        }

        return (step / (z + step) / z) * (0.5 + ((x + y) * difference));
    }

    /// <summary>
    /// Gets <c>µ - ln(1 + µ)</c>, which is never negative. The caller supplies <c>1 + µ</c> too, because adding
    /// one would round away a <paramref name="ratio"/> near zero.
    /// </summary>
    public static double Deviance(double mu, double ratio)
    {
        if (Math.Abs(mu) > 0.5)
        {
            return mu - Math.Log(ratio);
        }

        // ln(1 + µ) is 2 atanh(s).
        var s = mu / (2.0 + mu);
        var square = s * s;
        return s * (mu - (2.0 * square * AtanhTail(square)));
    }

    /// <summary>
    /// Gets half of <paramref name="mean"/> times the <see cref="Deviance"/> of <paramref name="x"/> from it. The
    /// product stays in range when the ratio of the two does not.
    /// </summary>
    /// <param name="x">A positive finite number.</param>
    /// <param name="mean">A positive finite number.</param>
    public static double HalfScaledDeviance(double x, double mean)
    {
        var difference = x - mean;
        var ratio = x / mean;

        if (Math.Abs(difference) <= 0.5 * mean)
        {
            return 0.5 * mean * Deviance(difference / mean, ratio);
        }

        var logRatio = ratio is > 1e-290 and < double.PositiveInfinity ? Math.Log(ratio) : Math.Log(x) - Math.Log(mean);
        return 0.5 * (difference - (mean * logRatio));
    }

    /// <summary>Gets the log density at the peak of a unit-rate gamma distribution with a shape above one.</summary>
    public static double LogPeak(double shape, double stirlingError)
    {
        // At the peak s = shape - 1, combine the logarithm of sˢ exp(-s) with Stirling's formula for Γ(shape)
        // before evaluating either. Otherwise the two large terms nearly cancel.
        var s = shape - 1.0;
        return 1.0
            - (s * LogOnePlus(1.0 / s))
            - (0.5 * Math.Log(shape))
            - stirlingError
            - NormalFunctions.LogSqrtTwoPi;
    }

    /// <summary>Gets <c>ln(1 + x)</c>, with full accuracy for an <paramref name="x"/> near zero.</summary>
    public static double LogOnePlus(double x)
    {
        return Math.Abs(x) > 0.5 ? Math.Log(1.0 + x) : x - Deviance(x, 1.0 + x);
    }

    /// <summary>
    /// Gets <c>exp(x) - 1</c>, with full accuracy for an <paramref name="x"/> near zero, where <c>double.ExpM1</c> loses
    /// digits.
    /// </summary>
    public static double ExpMinusOne(double x)
    {
        // Halving can lose the last bit or round to zero. In this range exp(x) - 1 rounds to x itself.
        if (Math.Abs(x) < 2.0 * DoubleConstants.SmallestNormal)
        {
            return x;
        }

        return Math.Abs(x) < 1.0 ? 2.0 * Math.Sinh(0.5 * x) * Math.Exp(0.5 * x) : Math.Exp(x) - 1.0;
    }

    /// <summary>Gets <c>1 - exp(-x)</c> for an argument from zero to one without subtracting nearly equal values.</summary>
    public static double OneMinusExpNegative(double x)
    {
        // Halving a subnormal x can round it to zero. Below 1e-8 the third term, x³ / 6, is too small to matter.
        return x < 1e-8 ? x - (0.5 * x * x) : 2.0 * Math.Sinh(0.5 * x) * Math.Exp(-0.5 * x);
    }

    /// <summary>
    /// Gets <c>zᵃ exp(-z) / Γ(a + 1)</c> times a factor and over a divisor, where <c>a</c> and <c>z</c> are half the
    /// degrees of freedom and half the argument.
    /// </summary>
    /// <param name="degreesOfFreedom">Twice the shape.</param>
    /// <param name="x">Twice the argument, which is positive and finite.</param>
    /// <param name="stirlingError">The <see cref="StirlingError"/> of the shape.</param>
    /// <param name="factor">The factor.</param>
    /// <param name="divisor">The divisor.</param>
    public static double Front(
        double degreesOfFreedom, double x, double stirlingError, double factor, double divisor = 1.0)
    {
        return FrontWithExcess(degreesOfFreedom, x, x - degreesOfFreedom, stirlingError, factor, divisor);
    }

    /// <summary>Gets <see cref="Front"/> with x minus the degrees of freedom computed separately.</summary>
    public static double FrontWithExcess(
        double degreesOfFreedom, double x, double excess, double stirlingError, double factor, double divisor = 1.0)
    {
        var a = 0.5 * degreesOfFreedom;

        return ScaledExp(
            -(a * DevianceOf(x, degreesOfFreedom, excess)) - stirlingError,
            factor / (NormalFunctions.SqrtTwoPi * Math.Sqrt(a)),
            divisor);
    }

    /// <summary>
    /// Gets <see cref="Front"/> for an argument so near zero that its exponential is one. The argument can be too small
    /// for a <see cref="double"/>, so this takes its logarithm.
    /// </summary>
    /// <param name="degreesOfFreedom">Twice the shape.</param>
    /// <param name="logX">The natural logarithm of twice the argument.</param>
    /// <param name="stirlingError">The <see cref="StirlingError"/> of the shape.</param>
    /// <param name="factor">The factor.</param>
    /// <param name="divisor">The divisor.</param>
    public static double FrontNearZero(
        double degreesOfFreedom, double logX, double stirlingError, double factor, double divisor)
    {
        var a = 0.5 * degreesOfFreedom;

        return ScaledExp(
            (a * (1.0 + logX - Math.Log(degreesOfFreedom))) - stirlingError,
            factor / (NormalFunctions.SqrtTwoPi * Math.Sqrt(a)),
            divisor);
    }

    /// <summary>
    /// Estimates the natural logarithm of the chi-squared value with <paramref name="probability"/> in one tail.
    /// </summary>
    /// <param name="degreesOfFreedom">Twice the shape.</param>
    /// <param name="stirlingError">The <see cref="StirlingError"/> of the shape.</param>
    /// <param name="probability">The probability in the tail, from 0 to 0.5.</param>
    /// <param name="upper">Whether the tail is the upper one.</param>
    public static double EstimateLogQuantile(
        double degreesOfFreedom, double stirlingError, double probability, bool upper)
    {
        // Wilson and Hilferty's cube of a normal value is close unless it is near or below zero.
        var z = NormalFunctions.UpperQuantile(probability);
        var spread = 2.0 / (9.0 * degreesOfFreedom);
        var root = 1.0 - spread + ((upper ? z : -z) * Math.Sqrt(spread));

        if (root > 0.3)
        {
            return Math.Log(degreesOfFreedom) + (3.0 * Math.Log(root));
        }

        if (upper)
        {
            return 0.0;
        }

        // Near zero the lower tail is (x / 2)ᵃ / Γ(a + 1), and ln Γ(a + 1) comes from Stirling's formula.
        var a = 0.5 * degreesOfFreedom;
        var logGamma = (a * (Math.Log(a) - 1.0))
            + Math.Log(NormalFunctions.SqrtTwoPi * Math.Sqrt(a))
            + stirlingError;

        return ((Math.Log(probability) + logGamma) / a) + Math.Log(2.0);
    }

    /// <summary>
    /// Gets <c>exp(x) factor / divisor</c>. The exponential can be too small for a <see cref="double"/> when the
    /// result is not, and then this divides its square root, or its fourth root when that is too small as well.
    /// </summary>
    public static double ScaledExp(double x, double factor, double divisor)
    {
        if (x > -600.0)
        {
            return Math.Exp(x) * factor / divisor;
        }

        if (x > -1400.0)
        {
            var root = Math.Exp(0.5 * x);
            return root * factor / divisor * root;
        }

        var fourthRoot = Math.Exp(0.25 * x);
        return fourthRoot * factor / divisor * fourthRoot * fourthRoot * fourthRoot;
    }

    /// <summary>Gets the lower and the upper regularized incomplete gamma function.</summary>
    /// <param name="degreesOfFreedom">Twice the shape.</param>
    /// <param name="x">Twice the argument, which is positive and finite.</param>
    /// <param name="stirlingError">The <see cref="StirlingError"/> of the shape.</param>
    /// <param name="whole">What the two add up to, which is one or a power of two.</param>
    public static (double Lower, double Upper) Tails(
        double degreesOfFreedom, double x, double stirlingError, double whole)
    {
        return TailsWithExcess(degreesOfFreedom, x, x - degreesOfFreedom, stirlingError, whole);
    }

    /// <summary>Gets <see cref="Tails"/> with x minus the degrees of freedom computed separately.</summary>
    public static (double Lower, double Upper) TailsWithExcess(
        double degreesOfFreedom, double x, double excess, double stirlingError, double whole)
    {
        var a = 0.5 * degreesOfFreedom;
        var z = 0.5 * x;
        var mu = excess / degreesOfFreedom;

        if (a >= SmallestExpandedShape && Math.Abs(mu) < 1.5)
        {
            var deviance = Deviance(mu, x / degreesOfFreedom);
            var eta = Math.CopySign(Math.Sqrt(2.0 * deviance), mu);

            if (Math.Abs(eta) <= LargestExpandedEta)
            {
                return Expansion(a, eta, deviance, whole);
            }
        }

        var front = FrontWithExcess(degreesOfFreedom, x, excess, stirlingError, whole);

        // The fraction is slow near zero. With a shape under a half the upper tail is small well before one, so 1
        // minus the lower tail would lose digits.
        if (z <= Math.Max(a, a < 0.5 ? 0.25 : 1.0))
        {
            var lower = front * Series(a, z);
            return (lower, whole - lower);
        }

        var upper = front * a * Fraction(a, z);
        return (whole - upper, upper);
    }

    /// <summary>
    /// Gets the <see cref="Deviance"/> of a positive value from a mean, also when their ratio is out of range.
    /// </summary>
    private static double DevianceOf(double x, double mean, double excess)
    {
        var mu = excess / mean;
        var ratio = x / mean;

        return double.IsInfinity(ratio) ? double.PositiveInfinity
            : ratio < 1e-290 ? mu - (Math.Log(x) - Math.Log(mean))
            : Deviance(mu, ratio);
    }

    /// <summary>Sums <c>1 + x / (a + 1) + x² / ((a + 1) (a + 2)) + …</c>.</summary>
    private static double Series(double a, double x)
    {
        var sum = 1.0;
        var term = 1.0;

        for (var n = 1.0; term > sum * Negligible; n++)
        {
            term *= x / (a + n);
            sum += term;
        }

        return sum;
    }

    /// <summary>
    /// Evaluates <c>1 / (x + 1 - a - 1 (1 - a) / (x + 3 - a - 2 (2 - a) / (x + 5 - a - …)))</c> from the front,
    /// by Lentz's method.
    /// </summary>
    internal static double Fraction(double a, double x)
    {
        var b = x - a + 1.0;
        var c = double.PositiveInfinity;
        var d = 1.0 / b;
        var result = d;

        for (var n = 1.0; ; n++)
        {
            var numerator = n * (a - n);
            b += 2.0;
            d = 1.0 / ((numerator * d) + b);
            c = b + (numerator / c);
            var factor = c * d;
            result *= factor;

            if (Math.Abs(factor - 1.0) <= 4.0 * Negligible)
            {
                return result;
            }
        }
    }

    /// <summary>Evaluates Temme's expansion, which holds for a large shape on both sides of the mean.</summary>
    private static (double Lower, double Upper) Expansion(
        double a, double eta, double deviance, double whole)
    {
        const int Length = DistributionCoefficients.GammaExpansionLength;
        var coefficients = DistributionCoefficients.GammaExpansion;
        var sum = 0.0;

        for (var order = (coefficients.Length / Length) - 1; order >= 0; order--)
        {
            var row = coefficients.Slice(order * Length, Length);
            var value = 0.0;

            for (var i = Length - 1; i >= 0; i--)
            {
                value = Math.FusedMultiplyAdd(value, eta, row[i]);
            }

            sum = (sum / a) + value;
        }

        // The tail on the far side of the mean from the argument, which is the larger, is 1 minus the other.
        var correction = sum / (NormalFunctions.SqrtTwoPi * Math.Sqrt(a));
        var tail = NormalFunctions.ScaledTail(Math.Sqrt(2.0 * a * deviance));
        var gaussian = ScaledExp(-a * deviance, whole, 1.0);

        if (eta > 0.0)
        {
            var upper = gaussian * (tail + correction);
            return (whole - upper, upper);
        }

        var lower = gaussian * (tail - correction);
        return (lower, whole - lower);
    }

    // Fit the small corrections directly, without subtracting the leading terms from a rounded log gamma
    // or digamma. The change of variable maps [1/2, 12] to [0.46, -0.46].
    private static double CorrectionPolynomial(double z, double[] coefficients) =>
        EvenOddPolynomial((1.0 / (z + 0.5)) - 0.54, coefficients);

    // Evaluate the even and odd powers independently so the processor can work on both at once. Every fit has an even
    // number of coefficients.
    private static double EvenOddPolynomial(double t, double[] coefficients)
    {
        var square = t * t;
        var even = coefficients[^2];
        var odd = coefficients[^1];
        for (var i = coefficients.Length - 4; i >= 0; i -= 2)
        {
            even = double.MultiplyAddEstimate(even, square, coefficients[i]);
            odd = double.MultiplyAddEstimate(odd, square, coefficients[i + 1]);
        }

        return double.MultiplyAddEstimate(odd, t, even);
    }

    /// <summary>Sums <c>1/3 + s/5 + s²/7 + …</c> for an <paramref name="s"/> up to a quarter.</summary>
    private static double AtanhTail(double s)
    {
        var terms = s > 0.05 ? 27 : s > 0.002 ? 13 : 6;
        var sum = 0.0;

        for (var i = terms - 1; i >= 0; i--)
        {
            sum = Math.FusedMultiplyAdd(sum, s, s_oddReciprocals[i]);
        }

        return sum;
    }
}
