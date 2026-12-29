// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// Fits a line to finite samples when rounding or scaling can hide their residuals or coefficients, or when a value is
/// too large for a <see cref="double"/>. The predictor must vary or, for a line through zero, have a nonzero value.
/// Each column has its own unit small enough to represent every observation as a whole number.
/// </summary>
internal static class ExactLinearRegression
{
    /// <summary>
    /// Gets whether two finite samples can be fitted here. A type that this cannot read exactly is rounded to
    /// <see cref="double"/>. Keep the fit based on offsets if rounding would erase all variation in either sample.
    /// </summary>
    internal static bool CanFit<TX, TY>(ReadOnlySpan<TX> x, ReadOnlySpan<TY> y, bool includeIntercept)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        return (ExactUnits<TX>.IsExact && ExactUnits<TY>.IsExact)
            || (CanRound(x, includeIntercept) && CanRound(y, includeIntercept));
    }

    private static bool CanRound<T>(ReadOnlySpan<T> values, bool includeIntercept)
        where T : struct, INumberBase<T>
    {
        if (ExactUnits<T>.IsIntegerType && !ExactUnits<T>.IsExact)
        {
            return false;
        }

        var first = NumericsNumberHelper.ConvertInputChecked<T, double>(values[0]);
        var varies = false;
        foreach (var item in values)
        {
            var value = NumericsNumberHelper.ConvertInputChecked<T, double>(item);
            if (!double.IsFinite(value))
            {
                return false;
            }

            varies |= value != first;
        }

        return !includeIntercept || varies;
    }

    internal static LinearRegressionResult Fit<TX, TY>(
        ReadOnlySpan<TX> x, ReadOnlySpan<TY> y, AlternativeHypothesis alternative, bool includeIntercept)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        var unitX = new ExactUnits<TX>(x);
        var unitY = new ExactUnits<TY>(y);
        BigInteger sumX = 0, sumY = 0, sumXX = 0, sumYY = 0, sumXY = 0;

        // The centered sums do not depend on an origin, and the offsets of close values can have far fewer digits.
        var originX = includeIntercept ? GetOrigin(unitX.Count(x[0])) : 0;
        var originY = includeIntercept ? GetOrigin(unitY.Count(y[0])) : 0;
        for (var i = 0; i < x.Length; i++)
        {
            var a = unitX.Count(x[i]);
            var b = unitY.Count(y[i]);
            if (!originX.IsZero)
            {
                a -= originX;
            }

            if (!originY.IsZero)
            {
                b -= originY;
            }

            if (includeIntercept)
            {
                sumX += a;
                sumY += b;
            }

            sumXX += a * a;
            sumYY += b * b;
            sumXY += a * b;
        }

        // With an intercept these are n times the centered sums of products. Without one they are the
        // raw sums. The determinant is exactly zero for a straight line, even for a slope such as 1/3.
        var n = includeIntercept ? x.Length : 1;
        var xx = (n * sumXX) - (sumX * sumX);
        var yy = (n * sumYY) - (sumY * sumY);
        var xy = (n * sumXY) - (sumX * sumY);
        var determinant = (xx * yy) - (xy * xy);

        // The intercept needs the sums of the values themselves.
        sumXX += originX * ((2 * sumX) + (n * originX));
        sumX += n * originX;
        sumY += n * originY;
        var degrees = x.Length - (includeIntercept ? 2 : 1);
        var scaleX = unitX.PerOne;
        var scaleY = unitY.PerOne;
        var slope = ExactUnits.Divide(xy * scaleX, xx * scaleY);
        var intercept = includeIntercept ? ExactUnits.Divide((sumY * xx) - (sumX * xy), n * xx * scaleY) : 0.0;

        // Take the square roots before restoring the scale. A variance can underflow while the
        // standard error is representable. The t statistic does not depend on either column's scale.
        var denominator = xx * degrees * scaleY * scaleY;
        var statistic = degrees == 0 ? double.NaN
            : determinant.IsZero ? xy.Sign * double.PositiveInfinity
            : xy.Sign * ExactUnits.Divide(degrees * xy * xy, determinant, squareRoot: true);
        return new LinearRegressionResult
        {
            Slope = slope,
            Intercept = intercept,
            HasIntercept = includeIntercept,
            Correlation = yy.IsZero ? double.NaN
                : determinant.IsZero ? xy.Sign : xy.Sign * ExactUnits.Divide(xy * xy, xx * yy, squareRoot: true),
            ResidualStandardDeviation = degrees == 0 ? double.NaN
                : ExactUnits.Divide(determinant, n * denominator, squareRoot: true),
            SlopeStandardError = degrees == 0 ? double.NaN
                : ExactUnits.Divide(determinant * scaleX * scaleX, xx * denominator, squareRoot: true),
            InterceptStandardError = !includeIntercept || degrees == 0 ? double.NaN
                : ExactUnits.Divide(determinant * sumXX, n * xx * denominator, squareRoot: true),
            Alternative = alternative,
            DegreesOfFreedom = degrees,
            Statistic = statistic,
            PValue = StudentTInference.GetPValue(statistic, degrees, alternative),
        };
    }

    // Subtracting an origin costs more than it saves unless the numbers are long.
    private static BigInteger GetOrigin(BigInteger first)
    {
        return first.GetBitLength() > 1024 ? first : 0;
    }
}
