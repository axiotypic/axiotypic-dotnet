// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// Fits a line to finite samples when rounding or scaling can hide their residuals or coefficients, or when an origin is
/// too large for a <see cref="double"/>. The predictor must vary or, for a line through zero, have a nonzero value.
/// Each column has its own unit small enough to represent every observation as a whole number.
/// </summary>
internal static class ExactLinearRegression
{
    /// <summary>
    /// Gets whether two finite samples can be fitted here. A type that this cannot read exactly is rounded to
    /// <see cref="double"/>, which can merge its values. Accept that only in the range of a <see cref="double"/>, where
    /// just the nearly perfect fits come here. Beyond it, every fit comes here for its intercept.
    /// </summary>
    internal static bool CanFit<TX, TY>(ReadOnlySpan<TX> x, ReadOnlySpan<TY> y)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        return (Units<TX>.IsExact && Units<TY>.IsExact) || (CanRound(x) && CanRound(y));
    }

    private static bool CanRound<T>(ReadOnlySpan<T> values)
        where T : struct, INumberBase<T>
    {
        if (Units<T>.IsIntegerType && !Units<T>.IsExact)
        {
            return false;
        }

        foreach (var item in values)
        {
            if (!double.IsFinite(NumericsNumberHelper.ConvertInputChecked<T, double>(item)))
            {
                return false;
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
            // A constant response has no correlation. One that only rounds to a constant keeps zero.
            Correlation = yy.IsZero && Units<TY>.IsExact ? double.NaN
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

    // Subtracting an origin costs more than it saves unless the numbers are long.
    private static BigInteger GetOrigin(BigInteger first)
    {
        return first.GetBitLength() > 1024 ? first : 0;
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

        // A unit is 2 to the power of minus this, or 10 for a decimal floating-point type.
        private readonly int _places;

        public Units(ReadOnlySpan<T> values)
        {
            if (typeof(T) == typeof(decimal))
            {
                PerOne = (BigInteger)DecimalScale;
                return;
            }

            if (IsDecimalFloatingPoint)
            {
                foreach (var item in values)
                {
                    _places = Math.Max(_places, -ReadDecimal(item).Exponent);
                }

                PerOne = BigInteger.Pow(10, _places);
                return;
            }

            if (!IsIntegerType)
            {
                foreach (var item in values)
                {
                    _places = Math.Max(_places, FractionBits(double.CreateChecked(item)));
                }
            }

            PerOne = BigInteger.One << _places;
        }

        public BigInteger PerOne { get; }

        // An integer can have more digits than a double, so read it directly. An integer type cannot hold a half. This
        // needs no list of types, and the caller can bring its own.
        public static bool IsIntegerType { get; } = T.IsInteger(T.One / (T.One + T.One));

        // Whether Count reads every value without rounding. The caller's own integer may not convert to BigInteger.
        public static bool IsExact { get; } = IsIntegerType
            ? INumberConversion<T>.ToChecked(T.Zero, out BigInteger _)
            : typeof(T) == typeof(decimal) || IsDecimalFloatingPoint || NumericsNumberHelper.IsComputedInDouble<T>();

        // Reading one of these through a double would round its fraction, and merge values that differ only in the last
        // of their digits.
        private static bool IsDecimalFloatingPoint =>
            typeof(T) == typeof(Decimal32)
            || typeof(T) == typeof(Decimal64)
            || typeof(T) == typeof(Decimal128)
            || typeof(T) == typeof(NaFloat<Decimal32>)
            || typeof(T) == typeof(NaFloat<Decimal64>)
            || typeof(T) == typeof(NaFloat<Decimal128>);

        public BigInteger Count(T item)
        {
            if (typeof(T) == typeof(decimal))
            {
                var number = decimal.CreateChecked(item);
                var whole = decimal.Truncate(number);
                return ((BigInteger)whole * PerOne) + (BigInteger)((number - whole) * DecimalScale);
            }

            if (IsDecimalFloatingPoint)
            {
                var (digits, exponent) = ReadDecimal(item);
                return digits * BigInteger.Pow(10, _places + exponent);
            }

            if (IsIntegerType)
            {
                return BigInteger.CreateChecked(item);
            }

            // Move only this value's fractional bits into the integer part in double precision. Applying
            // the whole column's shift to a large value could overflow before conversion to BigInteger.
            var value = double.CreateChecked(item);
            var bits = FractionBits(value);
            return (BigInteger)Math.ScaleB(value, bits) << (_places - bits);
        }

        // Get a whole number and the power of ten to multiply it by. Decimal128 holds every value of the narrower types.
        // BigInteger does not convert from it, but Int128 does, and has room for all its 34 digits. The first of them
        // has the exponent that ILogB gives, and the last is 33 places lower.
        private static (BigInteger Digits, int Exponent) ReadDecimal(T item)
        {
            var value = Decimal128.CreateChecked(item);
            if (value == Decimal128.Zero)
            {
                return (BigInteger.Zero, 0);
            }

            var exponent = Decimal128.ILogB(value) - 33;
            return (Int128.CreateChecked(Decimal128.ScaleB(value, -exponent)), exponent);
        }

        private static int FractionBits(double value)
        {
            return double.IsInteger(value) ? 0 : Math.Min(1074, 52 - Math.ILogB(value));
        }
    }
}
