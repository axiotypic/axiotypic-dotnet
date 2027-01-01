// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace Axiotypic.Numerics;

/// <summary>
/// Logarithms and the corrections of <see cref="GammaFunctions"/> for several arguments at once, one per vector lane. A
/// lane never depends on the values beside it, so a result has the same bits wherever its argument is.
/// </summary>
internal static class GammaLanes
{
    private const long OneBits = 0x3FF0_0000_0000_0000;
    private const long MantissaMask = 0x000F_FFFF_FFFF_FFFF;

    // The bits of √½, rounded down. Any number close to it would do.
    private const long RootHalfBits = 0x3FE6_A09E_0000_0000;

    // With these bits above it, an integer below 2⁵² is the mantissa of 2⁵² plus that integer.
    private const long IntegerBits = 0x4330_0000_0000_0000;
    private const double IntegerOffset = (1L << 52) + 1023.0;

    // ln(2) in two parts. The first ends in 32 zeros, so its product with an exponent is exact.
    private const double LogTwoHigh = 6.93147180369123816490e-01;
    private const double LogTwoLow = 1.90821492927058770002e-10;

    // A Debug build allocates each time it uses a span of constants. Read the coefficients only once.
    private static readonly double[] s_atanhTail = DistributionCoefficients.AtanhTail.ToArray();
    private static readonly double[] s_stirling = DistributionCoefficients.ScaledStirlingError.ToArray();
    private static readonly double[] s_digamma = DistributionCoefficients.ScaledDigammaError.ToArray();

    // The series of GammaFunctions for arguments from 12, in powers of -1 / z², starting with the highest.
    private static readonly double[] s_stirlingSeries =
        [1.0 / 156.0, 691.0 / 360_360.0, 1.0 / 1_188.0, 1.0 / 1_680.0, 1.0 / 1_260.0, 1.0 / 360.0, 1.0 / 12.0];
    private static readonly double[] s_digammaSeries =
        [1.0 / 12.0, 691.0 / 32_760.0, 1.0 / 132.0, 1.0 / 240.0, 1.0 / 252.0, 1.0 / 120.0, 1.0 / 12.0];

    /// <summary>
    /// Whether this code runs as vector instructions with fused multiply-add. Without them each lane needs a function
    /// call, and the scalar functions are faster.
    /// </summary>
    /// <remarks>
    /// Native AOT compiles for processors without these instructions unless the project names a newer set. There
    /// <see cref="Fma.IsSupported"/> asks the processor at run time, and only the size of the vectors shows what the
    /// compiled code can use.
    /// </remarks>
    public static bool IsHardwareAccelerated =>
        (Vector256.IsHardwareAccelerated && Fma.IsSupported) || AdvSimd.Arm64.IsSupported;

    /// <summary>Gets the natural logarithm of each positive, finite and normal value.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector<double> Log(Vector<double> x)
    {
        var (exponent, fraction) = Split(x);
        return Combine(exponent, fraction, Deviance(fraction));
    }

    /// <summary>
    /// Gets <c>ln(1 + µ)</c> for each lane. Where <paramref name="near"/> is set it also gets <c>µ - ln(1 + µ)</c>,
    /// which is never negative, with full relative accuracy.
    /// </summary>
    /// <param name="mu">A value from -1/2 to 1/2 where <paramref name="near"/> is set.</param>
    /// <param name="ratio"><c>1 + µ</c>, which must be positive, finite and normal where it is used.</param>
    /// <param name="near">Where the absolute value of µ is at most a half. The ratio is used elsewhere.</param>
    /// <param name="deviance"><c>µ - ln(1 + µ)</c>, which has no meaning in the other lanes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector<double> LogOnePlus(
        Vector<double> mu, Vector<double> ratio, Vector<long> near, out Vector<double> deviance)
    {
        var (exponent, fraction) = Split(ratio);
        exponent = Vector.ConditionalSelect(near, Vector<double>.Zero, exponent);
        fraction = Vector.ConditionalSelect(near, mu, fraction);
        deviance = Deviance(fraction);
        return Combine(exponent, fraction, deviance);
    }

    /// <summary>Gets <see cref="GammaFunctions.StirlingError"/> for arguments from 1e-300.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector<double> StirlingError(Vector<double> z)
    {
        var half = new Vector<double>(0.5);
        var small = Vector.LessThan(z, half);
        if (Vector.NoneWhereAllBitsSet(small))
        {
            return StirlingCorrection(z);
        }

        // Below the fit take one step, as the scalar function does.
        var next = Vector.ConditionalSelect(small, z + Vector<double>.One, z);
        var step = ((z + half) * Log((z + Vector<double>.One) / z)) - Vector<double>.One;
        return StirlingCorrection(next) + Vector.ConditionalSelect(small, step, Vector<double>.Zero);
    }

    /// <summary>Gets <see cref="GammaFunctions.DigammaRemainder"/> for arguments from 1e-300.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector<double> DigammaRemainder(Vector<double> z)
    {
        var half = new Vector<double>(0.5);
        var small = Vector.LessThan(z, half);
        if (Vector.NoneWhereAllBitsSet(small))
        {
            return DigammaCorrection(z, -half);
        }

        var next = Vector.ConditionalSelect(small, z + Vector<double>.One, z);
        var step = Log((z + Vector<double>.One) / z);
        return DigammaCorrection(next, Vector.ConditionalSelect(small, half, -half))
            - Vector.ConditionalSelect(small, step, Vector<double>.Zero);
    }

    // Writes x as 2ⁿ (1 + f), with 1 + f from √½ to √2, and returns n and f.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (Vector<double> Exponent, Vector<double> Fraction) Split(Vector<double> x)
    {
        var shifted = Vector.AsVectorInt64(x) + new Vector<long>(OneBits - RootHalfBits);
        var exponent = Vector.ShiftRightLogical(shifted, 52) | new Vector<long>(IntegerBits);
        var mantissa = (shifted & new Vector<long>(MantissaMask)) + new Vector<long>(RootHalfBits);
        return (Vector.AsVectorDouble(exponent) - new Vector<double>(IntegerOffset),
            Vector.AsVectorDouble(mantissa) - Vector<double>.One);
    }

    // Gets n ln(2) + f - (f - ln(1 + f)).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<double> Combine(Vector<double> exponent, Vector<double> fraction, Vector<double> deviance)
    {
        var low = Vector.FusedMultiplyAdd(exponent, new Vector<double>(-LogTwoLow), deviance);
        return (exponent * new Vector<double>(LogTwoHigh)) + (fraction - low);
    }

    // Gets f - ln(1 + f) for an f from -1/2 to 1/2. This is GammaFunctions.Deviance with a shorter polynomial.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<double> Deviance(Vector<double> f)
    {
        var s = f / (f + new Vector<double>(2.0));
        var square = s * s;
        return s * Vector.FusedMultiplyAdd(square * new Vector<double>(-2.0), Polynomial(square, s_atanhTail), f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<double> StirlingCorrection(Vector<double> z)
    {
        var fitted = Vector.LessThan(z, new Vector<double>(12.0));
        if (Vector.NoneWhereAllBitsSet(fitted))
        {
            return StirlingSeries(z);
        }

        var correction = Polynomial(Fitted(z), s_stirling) / z;
        return Vector.AllWhereAllBitsSet(fitted)
            ? correction
            : Vector.ConditionalSelect(fitted, correction, StirlingSeries(z));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<double> DigammaCorrection(Vector<double> z, Vector<double> leading)
    {
        var fitted = Vector.LessThan(z, new Vector<double>(12.0));
        if (Vector.NoneWhereAllBitsSet(fitted))
        {
            return DigammaSeries(z, leading);
        }

        var correction = (leading + Polynomial(Fitted(z), s_digamma)) / z;
        return Vector.AllWhereAllBitsSet(fitted)
            ? correction
            : Vector.ConditionalSelect(fitted, correction, DigammaSeries(z, leading));
    }

    // The variable of both fits.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<double> Fitted(Vector<double> z) =>
        (Vector<double>.One / (z + new Vector<double>(0.5))) - new Vector<double>(0.54);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<double> StirlingSeries(Vector<double> z)
    {
        var r = Vector<double>.One / z;
        return r * Series(r, s_stirlingSeries);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<double> DigammaSeries(Vector<double> z, Vector<double> leading)
    {
        var r = Vector<double>.One / z;
        return r * Vector.FusedMultiplyAdd(r, Series(r, s_digammaSeries), leading);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<double> Series(Vector<double> r, double[] coefficients)
    {
        var s = -(r * r);
        var sum = new Vector<double>(coefficients[0]);
        for (var i = 1; i < coefficients.Length; i++)
        {
            sum = Vector.FusedMultiplyAdd(sum, s, new Vector<double>(coefficients[i]));
        }

        return sum;
    }

    // Takes the coefficients in ascending order. The even and the odd powers do not wait for each other.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<double> Polynomial(Vector<double> x, double[] coefficients)
    {
        var square = x * x;
        var last = coefficients.Length - 1;
        var high = new Vector<double>(coefficients[last]);
        var low = new Vector<double>(coefficients[last - 1]);
        var i = last - 2;
        for (; i > 0; i -= 2)
        {
            high = Vector.FusedMultiplyAdd(high, square, new Vector<double>(coefficients[i]));
            low = Vector.FusedMultiplyAdd(low, square, new Vector<double>(coefficients[i - 1]));
        }

        // With an odd number of coefficients the highest power is even.
        return i == 0
            ? Vector.FusedMultiplyAdd(
                low, x, Vector.FusedMultiplyAdd(high, square, new Vector<double>(coefficients[0])))
            : Vector.FusedMultiplyAdd(high, x, low);
    }
}
