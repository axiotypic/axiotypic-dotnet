// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>The upper tail of the standard normal distribution and its inverse.</summary>
internal static partial class NormalFunctions
{
    /// <summary>The square root of 2π.</summary>
    public const double SqrtTwoPi = 2.5066282746310005;

    /// <summary>The natural logarithm of the square root of 2π.</summary>
    public const double LogSqrtTwoPi = 0.91893853320467274;

    /// <summary>
    /// Above this, half the square of a quotient needs <see cref="LargeHalfSquare"/>. It overflows at about 1.9e154.
    /// </summary>
    public const double LargeQuotient = 1e154;

    // The quantile has one series within 0.375 of a probability of 1/2, by the square of that distance, and more in the
    // tails, by r = √(-ln p). The first of those runs from √(ln 8), where the center ends, to 4.
    private const double CenterWidth = 0.375;
    private const double MiddleSquare = 0.5 * CenterWidth * CenterWidth;
    private const double SqrtLogEight = 1.4420268866008828;
    private const double NearTailEnd = 4.0;

    /// <summary>
    /// Gets the upper tail at a nonnegative <paramref name="y"/> plus a <paramref name="remainder"/> too small
    /// to change it. A weight of two combines both tails before either can round to zero.
    /// </summary>
    public static double Tail(double y, double remainder = 0.0, double weight = 1.0)
    {
        // The smallest subnormal number is about exp(-38.6² / 2).
        if (y > 40.0)
        {
            return 0.0;
        }

        var (exponent, correction) = HalfSquare(y);
        var scaled = weight * (ScaledTail(y) - (remainder / SqrtTwoPi));

        // Below about -708 the exponential itself loses digits. Round only once, after applying the weight.
        return exponent < -700.0
            ? GammaFunctions.ScaledExp(exponent, correction * scaled, 1.0)
            : Math.Exp(exponent) * correction * scaled;
    }

    /// <summary>
    /// Gets <c>exp(y² / 2)</c> times the upper tail, for a <paramref name="y"/> that is not negative.
    /// </summary>
    public static double ScaledTail(double y)
    {
        return Chebyshev(DistributionCoefficients.ScaledUpperNormal, (y - 5.0) / (y + 5.0)) / (y + 5.0);
    }

    /// <summary>
    /// Gets <c>weight exp(-y² / 2) / (scale √(2π))</c>. The scale can bring the result back into range.
    /// </summary>
    public static double Density(double y, double scale, double weight = 1.0)
    {
        // Beyond this even the smallest scale leaves nothing.
        if (Math.Abs(y) > 60.0)
        {
            return 0.0;
        }

        var (exponent, correction) = HalfSquare(y);
        return GammaFunctions.ScaledExp(exponent, weight * correction / SqrtTwoPi, scale);
    }

    /// <summary>
    /// Gets <c>(d / s)² / 2</c> for a quotient over <see cref="LargeQuotient"/> in size. The result is near the end of
    /// the range of a <see cref="double"/>, where the rounding of the quotient could carry it over.
    /// </summary>
    /// <param name="difference">The number d, rounded.</param>
    /// <param name="remainder">What the rounding of d leaves out.</param>
    /// <param name="scale">The positive number s.</param>
    public static double LargeHalfSquare(double difference, double remainder, double scale)
    {
        var z = difference / scale;

        // Half the square of this is out of range, and the steps below need a finite product.
        if (Math.Abs(z) >= 2e154)
        {
            return double.PositiveInfinity;
        }

        // Work with a sixteenth of the result, so that only the last step can overflow.
        var rest = (Math.FusedMultiplyAdd(-z, scale, difference) + remainder) / scale;
        var (half, sixteenth) = (0.5 * z, 0.0625 * z);
        var product = half * sixteenth;
        var error = Math.FusedMultiplyAdd(half, sixteenth, -product) + (sixteenth * rest);
        return 16.0 * (product + error);
    }

    /// <summary>
    /// Gets <c>-y² / 2</c>, and a factor that corrects its exponential for the rounding of the square.
    /// </summary>
    private static (double Exponent, double Correction) HalfSquare(double y)
    {
        var square = y * y;
        return (-0.5 * square, 1.0 - (0.5 * Math.FusedMultiplyAdd(y, y, -square)));
    }

    /// <summary>
    /// Gets the value that a standard normal value exceeds with <paramref name="probability"/>, between 0 and 1.
    /// </summary>
    public static double UpperQuantile(double probability)
    {
        var fromCenter = 0.5 - probability;

        if (Math.Abs(fromCenter) <= CenterWidth)
        {
            return CentralQuantile(fromCenter);
        }

        // 1 - p is exact for a p over 0.5.
        return fromCenter < 0.0 ? -TailQuantile(1.0 - probability) : TailQuantile(probability);
    }

    /// <summary>Gets the value that a standard normal value is below with <paramref name="probability"/>, between 0 and 1.</summary>
    public static double Quantile(double probability)
    {
        // This gives the same bits as NormalDistribution.Standard, whose median is a positive zero.
        return probability <= 0.5 ? 0.0 - UpperQuantile(probability) : UpperQuantile(1.0 - probability);
    }

    /// <summary>
    /// Gets the probabilities that a standard normal value is within a distance of zero, and beyond it, times
    /// <paramref name="whole"/>. The distance is not negative.
    /// </summary>
    public static (double Within, double Beyond) MagnitudeTails(double y, double whole)
    {
        if (y > 0.7)
        {
            var beyond = Tail(y, weight: 2.0 * whole);
            return (whole - beyond, beyond);
        }

        // Near zero 1 minus the tails would lose digits. This is √(2 / π) y exp(-y² / 2) (1 + y² / 3 + y⁴ / 15 + …),
        // DLMF 7.6.2, https://dlmf.nist.gov/7.6.E2.
        var square = y * y;
        var sum = 1.0;
        var term = 1.0;

        for (var odd = 3.0; term > sum * GammaFunctions.Negligible; odd += 2.0)
        {
            term *= square / odd;
            sum += term;
        }

        var within = 2.0 / SqrtTwoPi * y * Math.Exp(-0.5 * square) * sum * whole;
        return (within, whole - within);
    }

    /// <summary>
    /// Gets the distance from zero that a standard normal value is beyond with <paramref name="probability"/>, from 0 to
    /// 0.5.
    /// </summary>
    public static double MagnitudeBeyond(double probability)
    {
        // Half of a subnormal number can round.
        return probability < 1e-300
            ? TailQuantileOfLogarithm(Math.Log(probability) - Math.Log(2.0))
            : UpperQuantile(0.5 * probability);
    }

    /// <summary>
    /// Gets the distance from zero that a standard normal value is within with <paramref name="probability"/>. This keeps
    /// the digits of a small probability, which a tail close to a half loses.
    /// </summary>
    public static double MagnitudeWithin(double probability)
    {
        return probability <= 0.5 ? CentralQuantile(0.5 * probability) : MagnitudeBeyond(1.0 - probability);
    }

    private static double CentralQuantile(double fromCenter)
    {
        var scaled = ((fromCenter * fromCenter) - MiddleSquare) / MiddleSquare;
        return fromCenter * Chebyshev(DistributionCoefficients.CentralNormalQuantile, scaled);
    }

    private static double TailQuantile(double probability)
    {
        return TailQuantileOfLogarithm(Math.Log(probability));
    }

    private static double TailQuantileOfLogarithm(double logProbability)
    {
        if (double.IsNegativeInfinity(logProbability))
        {
            return double.PositiveInfinity;
        }

        var r = Math.Sqrt(-logProbability);

        return r switch
        {
            <= NearTailEnd => Chebyshev(
                DistributionCoefficients.NearNormalQuantile, Scale(r, SqrtLogEight, NearTailEnd)),
            <= 10.0 => Chebyshev(DistributionCoefficients.MiddleNormalQuantile, Scale(r, NearTailEnd, 10.0)),
            _ => Chebyshev(DistributionCoefficients.FarNormalQuantile, Scale(r, 10.0, 27.5)),
        };
    }

    private static double Scale(double value, double low, double high)
    {
        return ((value - low) - (high - value)) / (high - low);
    }

    /// <summary>Sums a Chebyshev series by Clenshaw's recurrence.</summary>
    private static double Chebyshev(ReadOnlySpan<double> series, double x)
    {
        var next = 0.0;
        var afterNext = 0.0;

        for (var i = series.Length - 1; i > 0; i--)
        {
            (next, afterNext) = (Math.FusedMultiplyAdd(2.0 * x, next, series[i] - afterNext), next);
        }

        return Math.FusedMultiplyAdd(x, next, series[0] - afterNext);
    }
}
