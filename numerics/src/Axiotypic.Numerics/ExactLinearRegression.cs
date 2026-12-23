// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// Fits a line to finite samples whose predictor varies, when rounding can hide their residuals. Each column has its
/// own unit small enough to represent every observation as a whole number.
/// </summary>
internal static class ExactLinearRegression
{
    /// <summary>
    /// Gets whether every value of a finite sample can be read. A type that holds fractions is read through
    /// <see cref="double"/>, and some of them have a wider range.
    /// </summary>
    internal static bool CanRead<T>(ReadOnlySpan<T> values)
        where T : struct, INumberBase<T>
    {
        if (!Units<T>.IsIntegerType)
        {
            foreach (var item in values)
            {
                if (!double.IsFinite(double.CreateChecked(item)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    internal static LinearRegressionResult Fit<TX, TY>(
        ReadOnlySpan<TX> x, ReadOnlySpan<TY> y, AlternativeHypothesis alternative, bool includeIntercept)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        var unitX = new Units<TX>(x);
        var unitY = new Units<TY>(y);
        BigInteger sumX = 0, sumY = 0, sumXX = 0, sumYY = 0, sumXY = 0;
        for (var i = 0; i < x.Length; i++)
        {
            var a = unitX.Count(x[i]);
            var b = unitY.Count(y[i]);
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
        var degrees = x.Length - (includeIntercept ? 2 : 1);
        var scaleX = unitX.PerOne;
        var scaleY = unitY.PerOne;
        var slope = Divide(xy * scaleX, xx * scaleY);
        var intercept = includeIntercept ? Divide((sumY * xx) - (sumX * xy), n * xx * scaleY) : 0.0;

        // Take the square roots before restoring the scale. A variance can underflow while the
        // standard error is representable. The t statistic does not depend on either column's scale.
        var denominator = xx * degrees * scaleY * scaleY;
        var statistic = degrees == 0 ? double.NaN
            : determinant.IsZero ? xy.Sign * double.PositiveInfinity
            : xy.Sign * Divide(degrees * xy * xy, determinant, squareRoot: true);
        return new LinearRegressionResult
        {
            Slope = slope,
            Intercept = intercept,
            HasIntercept = includeIntercept,
            Correlation = yy.IsZero ? double.NaN
                : determinant.IsZero ? xy.Sign : xy.Sign * Divide(xy * xy, xx * yy, squareRoot: true),
            ResidualStandardDeviation = degrees == 0 ? double.NaN
                : Divide(determinant, n * denominator, squareRoot: true),
            SlopeStandardError = degrees == 0 ? double.NaN
                : Divide(determinant * scaleX * scaleX, xx * denominator, squareRoot: true),
            InterceptStandardError = !includeIntercept || degrees == 0 ? double.NaN
                : Divide(determinant * sumXX, n * xx * denominator, squareRoot: true),
            Alternative = alternative,
            DegreesOfFreedom = degrees,
            Statistic = statistic,
            PValue = StudentTInference.GetPValue(statistic, degrees, alternative),
        };
    }

    // Form a quotient with 60 to 62 significant bits, then let the conversion from long round it to
    // double. An even shift lets us take a square root without halving an odd exponent.
    private static double Divide(BigInteger numerator, BigInteger denominator, bool squareRoot = false)
    {
        if (numerator.IsZero)
        {
            return 0.0;
        }

        var exponent = (int)(BigInteger.Abs(numerator).GetBitLength() - denominator.GetBitLength());
        var shift = 60 - (exponent & ~1);
        var quotient = shift >= 0 ? (numerator << shift) / denominator : numerator / (denominator << -shift);
        var value = (double)(long)quotient;
        return squareRoot ? Math.ScaleB(Math.Sqrt(value), -shift / 2) : Math.ScaleB(value, -shift);
    }

    private readonly struct Units<T> where T : struct, INumberBase<T>
    {
        private const decimal DecimalScale = 1e28m;
        private readonly int _bits;

        public Units(ReadOnlySpan<T> values)
        {
            if (typeof(T) == typeof(decimal))
            {
                PerOne = (BigInteger)DecimalScale;
                return;
            }

            if (!IsIntegerType)
            {
                foreach (var item in values)
                {
                    _bits = Math.Max(_bits, FractionBits(double.CreateChecked(item)));
                }
            }

            PerOne = BigInteger.One << _bits;
        }

        public BigInteger PerOne { get; }

        // An integer can have more digits than a double, so read it directly. An integer type cannot hold a half. This
        // needs no list of types, and the caller can bring its own.
        public static bool IsIntegerType { get; } = T.IsInteger(T.One / (T.One + T.One));

        public BigInteger Count(T item)
        {
            if (typeof(T) == typeof(decimal))
            {
                var number = decimal.CreateChecked(item);
                var whole = decimal.Truncate(number);
                return ((BigInteger)whole * PerOne) + (BigInteger)((number - whole) * DecimalScale);
            }

            if (IsIntegerType)
            {
                return BigInteger.CreateChecked(item);
            }

            // Move only this value's fractional bits into the integer part in double precision. Applying
            // the whole column's shift to a large value could overflow before conversion to BigInteger.
            var value = double.CreateChecked(item);
            var bits = FractionBits(value);
            return (BigInteger)Math.ScaleB(value, bits) << (_bits - bits);
        }

        private static int FractionBits(double value)
        {
            return double.IsInteger(value) ? 0 : Math.Min(1074, 52 - Math.ILogB(value));
        }
    }
}
